use crate::pairing::{hex, sha256};
use rustls::pki_types::{CertificateDer, PrivateKeyDer, PrivatePkcs8KeyDer};
use std::io;

pub struct Identity {
    pub certificate: CertificateDer<'static>,
    key: PrivatePkcs8KeyDer<'static>,
    pub id: String,
}

impl Identity {
    pub fn create() -> io::Result<Identity> {
        let key = rcgen::KeyPair::generate_for(&rcgen::PKCS_ECDSA_P256_SHA256).map_err(io::Error::other)?;
        let mut wanted = rcgen::CertificateParams::default();
        wanted.distinguished_name = rcgen::DistinguishedName::new();
        wanted.distinguished_name.push(rcgen::DnType::CommonName, "Lazy Control");
        let certificate = wanted.self_signed(&key).map_err(io::Error::other)?;
        Ok(Identity::from_parts(certificate.der().to_vec(), key.serialize_der()))
    }

    pub fn from_parts(certificate: Vec<u8>, key: Vec<u8>) -> Identity {
        let id = id_of(&certificate);
        Identity { certificate: certificate.into(), key: key.into(), id }
    }

    pub fn key(&self) -> PrivateKeyDer<'static> {
        self.key.clone_key().into()
    }

    pub fn secret_key(&self) -> &[u8] {
        self.key.secret_pkcs8_der()
    }
}

pub fn id_of(certificate: &[u8]) -> String {
    hex(&sha256(&[certificate]))
}
