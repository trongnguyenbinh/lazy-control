use crate::Broken;
use crate::identity::{Identity, id_of};
use crate::message::{Connection, Decoder, Message};
use rustls::client::danger::{HandshakeSignatureValid, ServerCertVerified, ServerCertVerifier};
use rustls::crypto::{CryptoProvider, verify_tls12_signature, verify_tls13_signature};
use rustls::pki_types::{CertificateDer, ServerName, UnixTime};
use rustls::server::danger::{ClientCertVerified, ClientCertVerifier};
use rustls::{ClientConfig, ClientConnection, DigitallySignedStruct, DistinguishedName, ServerConfig, ServerConnection, SignatureScheme};
use std::io::{self, Read, Write};
use std::net::SocketAddr;
use std::sync::{Arc, OnceLock};
use std::time::{Duration, Instant};
use tokio::net::TcpStream;
use tokio::sync::{mpsc, watch};

const TARGET: &str = "lazy-control";
const CHUNK: usize = 16 * 1024;
const FAREWELL: Duration = Duration::from_secs(1);
const SEND_LIMIT: Duration = Duration::from_secs(15);

#[derive(Debug)]
struct Pinned {
    expected: Option<String>,
    provider: Arc<CryptoProvider>,
}

impl Pinned {
    fn check(&self, shown: &CertificateDer<'_>) -> Result<(), rustls::Error> {
        match &self.expected {
            Some(expected) if *expected != id_of(shown) => Err(rustls::Error::InvalidCertificate(rustls::CertificateError::ApplicationVerificationFailure)),
            _ => Ok(()),
        }
    }

    fn schemes(&self) -> Vec<SignatureScheme> {
        self.provider.signature_verification_algorithms.supported_schemes()
    }
}

impl ServerCertVerifier for Pinned {
    fn verify_server_cert(
        &self,
        shown: &CertificateDer<'_>,
        _: &[CertificateDer<'_>],
        _: &ServerName<'_>,
        _: &[u8],
        _: UnixTime,
    ) -> Result<ServerCertVerified, rustls::Error> {
        self.check(shown).map(|()| ServerCertVerified::assertion())
    }

    fn verify_tls12_signature(
        &self,
        message: &[u8],
        shown: &CertificateDer<'_>,
        signed: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        verify_tls12_signature(message, shown, signed, &self.provider.signature_verification_algorithms)
    }

    fn verify_tls13_signature(
        &self,
        message: &[u8],
        shown: &CertificateDer<'_>,
        signed: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        verify_tls13_signature(message, shown, signed, &self.provider.signature_verification_algorithms)
    }

    fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
        self.schemes()
    }
}

impl ClientCertVerifier for Pinned {
    fn root_hint_subjects(&self) -> &[DistinguishedName] {
        &[]
    }

    fn verify_client_cert(&self, shown: &CertificateDer<'_>, _: &[CertificateDer<'_>], _: UnixTime) -> Result<ClientCertVerified, rustls::Error> {
        self.check(shown).map(|()| ClientCertVerified::assertion())
    }

    fn verify_tls12_signature(
        &self,
        message: &[u8],
        shown: &CertificateDer<'_>,
        signed: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        verify_tls12_signature(message, shown, signed, &self.provider.signature_verification_algorithms)
    }

    fn verify_tls13_signature(
        &self,
        message: &[u8],
        shown: &CertificateDer<'_>,
        signed: &DigitallySignedStruct,
    ) -> Result<HandshakeSignatureValid, rustls::Error> {
        verify_tls13_signature(message, shown, signed, &self.provider.signature_verification_algorithms)
    }

    fn supported_verify_schemes(&self) -> Vec<SignatureScheme> {
        self.schemes()
    }
}

struct Tls {
    connection: rustls::Connection,
    tcp: TcpStream,
}

struct Direct<'a>(&'a TcpStream);

impl Read for Direct<'_> {
    fn read(&mut self, target: &mut [u8]) -> io::Result<usize> {
        self.0.try_read(target)
    }
}

impl Write for Direct<'_> {
    fn write(&mut self, bytes: &[u8]) -> io::Result<usize> {
        self.0.try_write(bytes)
    }

    fn flush(&mut self) -> io::Result<()> {
        Ok(())
    }
}

impl Tls {
    fn send_some(&mut self) -> io::Result<()> {
        while self.connection.wants_write() {
            match self.connection.write_tls(&mut Direct(&self.tcp)) {
                Ok(0) => return Err(io::ErrorKind::WriteZero.into()),
                Ok(_) => {}
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => break,
                Err(error) => return Err(error),
            }
        }
        Ok(())
    }

    fn receive_some(&mut self) -> io::Result<()> {
        match self.connection.read_tls(&mut Direct(&self.tcp)) {
            Ok(0) => Err(io::ErrorKind::UnexpectedEof.into()),
            Ok(_) => self.connection.process_new_packets().map(drop).map_err(|error| io::Error::new(io::ErrorKind::InvalidData, error)),
            Err(error) if error.kind() == io::ErrorKind::WouldBlock => Ok(()),
            Err(error) => Err(error),
        }
    }

    fn plain(&mut self) -> io::Result<Vec<u8>> {
        let mut all = Vec::new();
        let mut part = [0; CHUNK];
        loop {
            match self.connection.reader().read(&mut part) {
                Ok(0) if all.is_empty() => return Err(io::ErrorKind::UnexpectedEof.into()),
                Ok(0) => return Ok(all),
                Ok(count) => all.extend_from_slice(&part[..count]),
                Err(error) if error.kind() == io::ErrorKind::WouldBlock => return Ok(all),
                Err(error) => return Err(error),
            }
        }
    }

    async fn flush(&mut self) -> io::Result<()> {
        self.send_some()?;
        while self.connection.wants_write() {
            self.tcp.writable().await?;
            self.send_some()?;
        }
        Ok(())
    }

    async fn handshake(&mut self) -> io::Result<()> {
        while self.connection.is_handshaking() {
            self.flush().await?;
            if self.connection.is_handshaking() {
                self.tcp.readable().await?;
                if let Err(error) = self.receive_some() {
                    let _ = self.send_some();
                    return Err(error);
                }
            }
        }
        self.flush().await
    }

    async fn carry(mut self, mut outgoing: mpsc::Receiver<Vec<u8>>, incoming: mpsc::Sender<Vec<u8>>, fault: Arc<OnceLock<String>>) {
        if let Err(error) = self.exchange(&mut outgoing, &incoming).await {
            let _ = fault.set(error.to_string());
        }
        drop(incoming);
        let farewell = async {
            while let Ok(message) = outgoing.try_recv() {
                self.connection.writer().write_all(&message)?;
            }
            self.connection.send_close_notify();
            self.flush().await
        };
        let _ = tokio::time::timeout(FAREWELL, farewell).await;
    }

    async fn exchange(&mut self, outgoing: &mut mpsc::Receiver<Vec<u8>>, incoming: &mpsc::Sender<Vec<u8>>) -> io::Result<()> {
        loop {
            let received = self.plain()?;
            if !received.is_empty() && incoming.send(received).await.is_err() {
                return Ok(());
            }
            self.send_some()?;
            let is_full = self.connection.wants_write();
            tokio::select! {
                ready = self.tcp.readable() => { ready?; self.receive_some()?; }
                ready = self.tcp.writable(), if is_full => ready?,
                message = outgoing.recv(), if !is_full => match message {
                    Some(message) => self.connection.writer().write_all(&message)?,
                    None => return Ok(()),
                },
                _ = incoming.closed() => return Ok(()),
            }
        }
    }
}

#[derive(Clone)]
pub struct Sender {
    outgoing: mpsc::Sender<Vec<u8>>,
    sent: Arc<watch::Sender<Instant>>,
}

impl Sender {
    pub async fn send(&self, message: &Message) -> io::Result<()> {
        let sending = tokio::time::timeout(SEND_LIMIT, self.outgoing.send(message.pack()));
        sending.await?.map_err(|_| io::Error::from(io::ErrorKind::BrokenPipe))?;
        self.sent.send_replace(Instant::now());
        Ok(())
    }

    pub fn send_now(&self, message: &Message) -> bool {
        self.outgoing.try_send(message.pack()).is_ok()
    }

    pub fn last_sent(&self) -> Instant {
        *self.sent.borrow()
    }
}

pub struct Receiver {
    incoming: mpsc::Receiver<Vec<u8>>,
    decoder: Decoder,
    fault: Arc<OnceLock<String>>,
    pub last_heard: Instant,
}

impl Receiver {
    pub async fn next(&mut self, connection: Connection) -> io::Result<Message> {
        loop {
            if let Some(message) = self.decoder.next(connection)? {
                return Ok(message);
            }
            let Some(bytes) = self.incoming.recv().await else {
                let why = self.fault.get().cloned().unwrap_or_default();
                return Err(io::Error::new(io::ErrorKind::UnexpectedEof, why));
            };
            self.last_heard = Instant::now();
            self.decoder.feed(&bytes);
        }
    }
}

pub struct Channel {
    pub peer: String,
    pub remote: SocketAddr,
    pub sender: Sender,
    pub receiver: Receiver,
}

pub struct Transport {
    certificate: CertificateDer<'static>,
    identity: Arc<Identity>,
    provider: Arc<CryptoProvider>,
    server: Arc<ServerConfig>,
}

impl Transport {
    pub fn new(identity: Arc<Identity>) -> io::Result<Transport> {
        let provider = Arc::new(rustls::crypto::aws_lc_rs::default_provider());
        let verifier = Arc::new(Pinned { expected: None, provider: provider.clone() });
        let mut server = ServerConfig::builder_with_provider(provider.clone())
            .with_safe_default_protocol_versions()
            .map_err(io::Error::other)?
            .with_client_cert_verifier(verifier)
            .with_single_cert(vec![identity.certificate.clone()], identity.key())
            .map_err(io::Error::other)?;
        server.session_storage = Arc::new(rustls::server::NoServerSessionStorage {});
        server.send_tls13_tickets = 0;
        Ok(Transport { certificate: identity.certificate.clone(), identity, provider, server: Arc::new(server) })
    }

    pub fn id(&self) -> &str {
        &self.identity.id
    }

    pub async fn accept(&self, tcp: TcpStream) -> io::Result<Channel> {
        let connection = ServerConnection::new(self.server.clone()).map_err(io::Error::other)?;
        open(connection.into(), tcp).await
    }

    pub async fn connect(&self, address: &str, expected: Option<&str>) -> io::Result<Channel> {
        let tcp = TcpStream::connect(address).await?;
        let verifier = Arc::new(Pinned { expected: expected.map(str::to_owned), provider: self.provider.clone() });
        let mut client = ClientConfig::builder_with_provider(self.provider.clone())
            .with_safe_default_protocol_versions()
            .map_err(io::Error::other)?
            .dangerous()
            .with_custom_certificate_verifier(verifier)
            .with_client_auth_cert(vec![self.certificate.clone()], self.identity.key())
            .map_err(io::Error::other)?;
        client.resumption = rustls::client::Resumption::disabled();
        let name = ServerName::try_from(TARGET).map_err(io::Error::other)?;
        open(ClientConnection::new(Arc::new(client), name).map_err(io::Error::other)?.into(), tcp).await
    }
}

async fn open(mut connection: rustls::Connection, tcp: TcpStream) -> io::Result<Channel> {
    tcp.set_nodelay(true)?;
    let remote = tcp.peer_addr()?;
    connection.set_buffer_limit(None);
    let mut tls = Tls { connection, tcp };
    tls.handshake().await?;
    let shown = tls.connection.peer_certificates().and_then(|all| all.first()).ok_or(Broken("the other side shows no certificate"))?;
    let peer = id_of(shown);
    let (outgoing, outbox) = mpsc::channel(64);
    let (inbox, incoming) = mpsc::channel(8);
    let fault = Arc::new(OnceLock::new());
    tokio::spawn(tls.carry(outbox, inbox, fault.clone()));
    let now = Instant::now();
    Ok(Channel {
        peer,
        remote,
        sender: Sender { outgoing, sent: Arc::new(watch::channel(now).0) },
        receiver: Receiver { incoming, decoder: Decoder::default(), fault, last_heard: now },
    })
}
