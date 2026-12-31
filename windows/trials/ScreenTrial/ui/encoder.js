const host = window.chrome.webview;
const slots = new Map();
let output = null;
let offset = 0;
let encoder = null;
let setup = null;
const numbers = new Map();

const fail = error => host.postMessage({ type: "failed", about: String(error) });

const send = chunk => {
  if (offset + chunk.byteLength > output.byteLength) offset = 0;
  chunk.copyTo(new Uint8Array(output, offset, chunk.byteLength));
  const number = numbers.get(chunk.timestamp);
  numbers.delete(chunk.timestamp);
  host.postMessage({ type: "chunk", number, offset, size: chunk.byteLength, isKey: chunk.type === "key" });
  offset += chunk.byteLength;
};

const start = async message => {
  setup = message;
  const config = {
    codec: message.codec,
    width: message.width,
    height: message.height,
    framerate: message.fps,
    bitrate: message.bitRate,
    latencyMode: "realtime",
    hardwareAcceleration: message.coding,
    avc: { format: "annexb" },
  };
  const support = await VideoEncoder.isConfigSupported(config);
  if (!support.supported) throw new Error(`not supported: ${message.codec} ${message.coding}`);
  encoder = new VideoEncoder({ output: send, error: fail });
  encoder.configure(config);
  host.postMessage({ type: "ready", about: `${message.codec} ${message.coding}, page is ${document.visibilityState}` });
};

const compress = message => {
  numbers.set(message.stamp, message.number);
  const frame = new VideoFrame(slots.get(message.slot), {
    format: "BGRX",
    codedWidth: setup.width,
    codedHeight: setup.height,
    timestamp: message.stamp,
  });
  host.postMessage({ type: "free", slot: message.slot });
  encoder.encode(frame, { keyFrame: message.isKey });
  frame.close();
};

host.addEventListener("sharedbufferreceived", event => {
  if (event.additionalData.slot < 0) output = event.getBuffer();
  else slots.set(event.additionalData.slot, new Uint8Array(event.getBuffer()));
});

host.addEventListener("message", event => {
  const message = event.data;
  if (message.type === "ping") host.postMessage({ type: "clock", at: performance.now() });
  else if (message.type === "start") start(message).catch(fail);
  else if (message.type === "picture") {
    try { compress(message); } catch (error) { fail(error); }
  }
});
