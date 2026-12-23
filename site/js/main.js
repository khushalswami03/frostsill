import { startDesktop } from "./desktop.js";
import { startSky } from "./sky.js";

const calm = matchMedia("(prefers-reduced-motion: reduce)");
const buttons = [...document.querySelectorAll("[data-pause]")];
const parts = [];
let paused = calm.matches;

function setPaused(value) {
  paused = value;
  for (const b of buttons) b.textContent = `${paused ? "Play" : "Pause"} ${b.dataset.pause}`;
  for (const part of parts) part.setPaused(paused);
}

/* Animal voices, fetched the first time each one is needed. */
const voices = new Map();
export function speak(name) {
  let voice = voices.get(name);
  if (!voice) voices.set(name, voice = new Audio(`audio/${name}.mp3`));
  for (const other of voices.values()) if (other !== voice) other.pause();
  voice.volume = 0.6;
  voice.currentTime = 0;
  voice.play().catch(() => {});
}

for (const button of document.querySelectorAll("[data-animal]")) {
  let timer;
  button.addEventListener("click", () => {
    speak(button.dataset.animal);
    button.classList.remove("calling");
    void button.offsetWidth;
    button.classList.add("calling");
    clearTimeout(timer);
    timer = setTimeout(() => button.classList.remove("calling"), 650);
  });
}

document.getElementById("elsewhere").hidden = /Windows/.test(navigator.userAgent);
document.getElementById("controls").hidden = false;
document.getElementById("hint").hidden = false;
for (const b of buttons) {
  b.hidden = false;
  b.addEventListener("click", () => setPaused(!paused));
}

parts.push(startSky());
await Promise.all([document.fonts.load('400 40px "Bagel Fat One"'), document.fonts.ready]).catch(() => {});
parts.push(startDesktop(speak));
setPaused(paused);
calm.addEventListener("change", () => setPaused(calm.matches));
