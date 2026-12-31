const codeBits = 32;
const codeBlock = 32;
const codeSample = 8;
const readEvery = 15;
const host = window.chrome.webview;
const canvas = document.getElementById("picture");
const context = canvas.getContext("2d", { alpha: false, desynchronized: true });
const small = new OffscreenCanvas(codeBits * codeSample, codeSample).getContext("2d", { willReadFrequently: true });
let input = null;
let decoder = null;
const numbers = new Map();

const fail = error => host.postMessage({ type: "failed", about: String(error) });

const readCode = frame => {
  small.drawImage(frame, 0, 0, codeBits * codeBlock, codeBlock, 0, 0, codeBits * codeSample, codeSample);
  const pixels = small.getImageData(0, codeSample / 2, codeBits * codeSample, 1).data;
  let code = 0;
  for (let bit = 0; bit < codeBits; bit++) if (pixels[(bit + 0.5) * codeSample * 4] > 127) code += 2 ** bit;
  return code;
};

const show = frame => {
  const number = numbers.get(frame.timestamp);
  numbers.delete(frame.timestamp);
  context.drawImage(frame, 0, 0);
  const at = performance.now();
  const code = number % readEvery === 0 ? readCode(frame) : null;
  frame.close();
  host.postMessage({ type: "shown", number, at, code });
};

const start = async message => {
  canvas.width = message.width;
  canvas.height = message.height;
  const config = { codec: message.codec, optimizeForLatency: true, hardwareAcceleration: message.coding };
  const support = await VideoDecoder.isConfigSupported(config);
  if (!support.supported) throw new Error(`not supported: ${message.codec} ${message.coding}`);
  decoder = new VideoDecoder({ output: show, error: fail });
  decoder.configure(config);
  host.postMessage({ type: "ready", about: `${message.codec} ${message.coding}, page is ${document.visibilityState}` });
};

host.addEventListener("sharedbufferreceived", event => { input = event.getBuffer(); });

host.addEventListener("message", event => {
  const message = event.data;
  if (message.type === "ping") host.postMessage({ type: "clock", at: performance.now() });
  else if (message.type === "start") start(message).catch(fail);
  else if (message.type === "chunk") {
    try {
      numbers.set(message.stamp, message.number);
      decoder.decode(new EncodedVideoChunk({
        type: message.isKey ? "key" : "delta",
        timestamp: message.stamp,
        data: new Uint8Array(input, message.offset, message.size),
      }));
    } catch (error) { fail(error); }
  }
});
