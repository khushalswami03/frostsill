/* The top of the page works like a small Frostsill desktop: snow settles on the headline, the window and the
   ground, and the ground snow can be rolled into balls. */

const TAU = Math.PI * 2;
const rand = (a, b) => a + Math.random() * (b - a);
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));

const PETS = {
  dog: { cw: 128, ch: 88, speed: 46 },
  cat: { cw: 117, ch: 85, speed: 34 },
  penguin: { cw: 73, ch: 90, speed: 20 },
  sheep: { cw: 115, ch: 83, speed: 16 },
};
const COL = 2;       // width of one column of settled snow, in pixels
const GROUND = 96;   // resting height of the ground snow
const MAX_BALL = 40;
const MAX_MAN = 230;

export function startDesktop(speak) {
  const hero = document.getElementById("hero");
  const canvas = document.getElementById("snow");
  const title = document.getElementById("hero-title");
  const win = document.getElementById("window");
  const bar = win.querySelector(".win-bar");
  const c = canvas.getContext("2d");
  const images = new Map();

  let W = 0, H = 0, wide = true, paused = false, visible = true, frame = 0, last = 0, clock = 0, wind = 0;
  let ground = new Float32Array(0), ledges = [], flakes = [], bits = [], balls = [], men = [], pets = [];
  let held = null, winShift = { x: 0, y: 0 }, drag = null;

  function image(name) {
    let img = images.get(name);
    if (!img) {
      img = new Image();
      img.src = `img/${name}.webp`;
      img.addEventListener("load", wake);
      images.set(name, img);
    }
    return img;
  }

  /* ---------- Places snow can settle ---------- */

  function makeLedge(x, tops, max, fill) {
    const n = tops.length, cap = new Float32Array(n), snow = new Float32Array(n);
    for (let i = 0; i < n; i++) {
      if (Number.isNaN(tops[i])) continue;
      // Steep parts of a letter hold less, and it thins out towards an edge.
      const l = i > 1 && !Number.isNaN(tops[i - 2]) ? tops[i - 2] : tops[i] + 5;
      const r = i < n - 2 && !Number.isNaN(tops[i + 2]) ? tops[i + 2] : tops[i] + 5;
      const slope = Math.max(Math.abs(l - tops[i]), Math.abs(r - tops[i])) / (2 * COL);
      cap[i] = max / (1 + slope * slope * 2.2);
    }
    for (let pass = 0; pass < 2; pass++)
      for (let i = 1; i < n - 1; i++) if (!Number.isNaN(tops[i])) cap[i] = (cap[i - 1] + cap[i] * 2 + cap[i + 1]) / 4;
    for (let i = 0; i < n; i++) snow[i] = cap[i] * fill;
    return { x, tops, cap, snow, dx: 0, dy: 0 };
  }

  function letterLedges(box, fill) {
    const style = getComputedStyle(title), size = parseFloat(style.fontSize);
    const node = title.firstChild, range = document.createRange(), lines = new Map();
    for (const word of node.data.matchAll(/\S+/g)) {
      range.setStart(node, word.index);
      range.setEnd(node, word.index + word[0].length);
      const r = range.getBoundingClientRect();
      const key = Math.round(r.top);
      if (!lines.has(key)) lines.set(key, []);
      lines.get(key).push({ text: word[0], r });
    }
    const pad = document.createElement("canvas"), p = pad.getContext("2d", { willReadFrequently: true });
    const out = [];
    for (const words of lines.values()) {
      const left = Math.floor(words[0].r.left) - 2, right = Math.ceil(words.at(-1).r.right) + 2, r = words[0].r;
      pad.width = right - left;
      pad.height = Math.ceil(r.height);
      p.font = `400 ${size}px "Bagel Fat One"`;
      p.textBaseline = "alphabetic";
      const m = p.measureText("H");
      const base = (r.height - m.fontBoundingBoxAscent - m.fontBoundingBoxDescent) / 2 + m.fontBoundingBoxAscent;
      for (const w of words) p.fillText(w.text, w.r.left - left, base);
      const px = p.getImageData(0, 0, pad.width, pad.height).data;
      const tops = new Float32Array(Math.floor(pad.width / COL)).fill(NaN);
      for (let i = 0; i < tops.length; i++)
        for (let y = 0; y < pad.height; y++)
          if (px[(y * pad.width + i * COL) * 4 + 3] > 110) { tops[i] = r.top - box.top + y; break; }
      out.push(makeLedge(left - box.left, tops, size * 0.12, fill));
    }
    return out;
  }

  function layout() {
    const box = hero.getBoundingClientRect(), dpr = Math.min(devicePixelRatio || 1, 2);
    if (!box.width) return;
    const first = !W, sameWidth = Math.abs(box.width - W) < 1;
    if (!first && sameWidth && Math.abs(box.height - H) < 1) return;
    if (!sameWidth) { winShift = { x: 0, y: 0 }; win.style.translate = ""; }
    W = box.width; H = box.height; wide = W > 760;
    canvas.width = Math.round(W * dpr);
    canvas.height = Math.round(H * dpr);
    c.setTransform(dpr, 0, 0, dpr, 0, 0);

    if (!sameWidth) {
      ground = new Float32Array(Math.ceil(W / COL) + 2);
      const a = rand(0, 6), b = rand(0, 6);
      for (let i = 0; i < ground.length; i++) ground[i] = rest(i, a, b);
    }
    ledges = letterLedges(box, 0.55);
    const w = win.getBoundingClientRect();
    const tops = new Float32Array(Math.floor((w.width - 6) / COL)).fill(w.top - box.top + 1);
    const top = makeLedge(w.left - box.left + 3, tops, 20, 0.6);
    for (let i = 0; i < tops.length; i++) {
      const edge = clamp(Math.min(i, tops.length - 1 - i) / 7, 0.12, 1), lump = 0.82 + 0.18 * Math.sin(i * 0.05 + 1);
      top.cap[i] = 20 * Math.sqrt(edge) * lump;
      top.snow[i] = top.cap[i] * 0.6;
    }
    top.window = true;
    ledges.push(top);

    const count = Math.round(clamp(W * H / 6500, 70, 230));
    flakes = Array.from({ length: count }, () => flake(true));
    if (!sameWidth) {
      balls = []; men = [];
      const names = wide ? ["dog", "cat", "penguin", "sheep"] : ["dog", "penguin"];
      pets = names.map((name, i) => ({
        name, ...PETS[name], img: image(`walk-${name}`), size: wide ? 1 : 0.85, x: W * (i + 0.6) / names.length, dir: i % 2 ? -1 : 1,
        walking: i % 2 === 0, timer: rand(1, 4), stride: 0, hop: 0, vy: 0, call: 0, blink: rand(1, 5),
      }));
    }
    wake();
  }

  const rest = (i, a = 1, b = 4) => GROUND + Math.sin(i * 0.012 + a) * 7 + Math.sin(i * 0.031 + b) * 3;
  const groundAt = (x) => ground[clamp(Math.round(x / COL), 0, ground.length - 1)] || 0;
  const groundY = (x) => H - groundAt(x);

  function flake(anywhere) {
    const near = Math.random();
    return { x: rand(-30, W + 30), y: anywhere ? rand(0, H) : rand(-30, -4), r: 0.9 + near * near * 2.5, v: 24 + near * 52, p: rand(0, TAU), near: near > 0.42 };
  }

  function settle(ledge, i, amount) {
    const { tops, snow, cap } = ledge;
    for (let k = -4; k <= 4; k++) {
      const j = i + k;
      if (j < 0 || j >= tops.length || Number.isNaN(tops[j]) || Math.abs(tops[j] - tops[i]) > 9) continue;
      snow[j] = Math.min(cap[j], snow[j] + amount * (1 - Math.abs(k) / 5));
    }
  }

  function heap(x, amount, spread = 6) {
    const i = Math.round(x / COL);
    for (let k = -spread; k <= spread; k++) {
      const j = i + k;
      if (j >= 0 && j < ground.length) ground[j] = Math.min(GROUND + 26, ground[j] + amount * (1 - Math.abs(k) / (spread + 1)));
    }
  }

  function brush(ledge, x, y, reach) {
    let swept = 0;
    const from = Math.floor((x - reach - ledge.x - ledge.dx) / COL), to = Math.ceil((x + reach - ledge.x - ledge.dx) / COL);
    for (let i = Math.max(0, from); i < Math.min(ledge.tops.length, to); i++) {
      const top = ledge.tops[i] + ledge.dy;
      if (Number.isNaN(top) || y < top - ledge.snow[i] - 12 || y > top + 10 || ledge.snow[i] < 0.6) continue;
      if (++swept % 3 === 0) bits.push(bit(ledge.x + ledge.dx + i * COL, top - ledge.snow[i], rand(-40, 40), rand(-60, 10)));
      ledge.snow[i] *= 0.25;
    }
    return swept;
  }

  const bit = (x, y, vx, vy) => ({ x, y, vx, vy, r: rand(1.2, 3.6), life: rand(0.7, 1.6) });

  function burst(ball) {
    const n = Math.round(10 + ball.r * 0.9);
    for (let i = 0; i < n; i++) {
      const a = rand(0, TAU), s = rand(30, 230);
      bits.push(bit(ball.x + Math.cos(a) * ball.r * 0.5, ball.y + Math.sin(a) * ball.r * 0.5, Math.cos(a) * s + ball.vx * 0.12, Math.sin(a) * s - 90));
    }
  }

  /* ---------- One step of time ---------- */

  function step(dt) {
    clock += dt;
    if (!paused) {
      wind = Math.sin(clock * 0.13) * 16 + Math.sin(clock * 0.41) * 7;
      for (let k = 0; k < flakes.length; k++) {
        const f = flakes[k], y0 = f.y;
        f.y += f.v * dt;
        f.x += (wind * f.r * 0.45 + Math.sin(clock * 1.1 + f.p) * 9) * dt;
        let landed = false;
        if (f.near) {
          for (const l of ledges) {
            const i = Math.round((f.x - l.x - l.dx) / COL);
            if (i < 0 || i >= l.tops.length || Number.isNaN(l.tops[i])) continue;
            const s = l.tops[i] + l.dy - l.snow[i];
            if (y0 <= s && f.y > s) { settle(l, i, 0.55); landed = true; break; }
          }
        }
        if (!landed && f.y > groundY(f.x) + 2) { heap(f.x, 0.16); landed = true; }
        if (landed || f.x < -50 || f.x > W + 50) flakes[k] = flake(false);
      }
      for (let i = 0; i < ground.length; i++) ground[i] += (rest(i) - ground[i]) * dt * 0.035;
      for (const pet of pets) walk(pet, dt);
    }
    for (const pet of pets) {
      pet.call = Math.max(0, pet.call - dt);
      if (pet.hop > 0 || pet.vy) {
        pet.hop += pet.vy * dt;
        pet.vy -= 900 * dt;
        if (pet.hop <= 0) { pet.hop = 0; pet.vy = 0; }
      }
    }
    for (const b of balls) moveBall(b, dt);
    balls = balls.filter((b) => !b.gone);
    for (const b of bits) {
      b.vy += 620 * dt; b.x += b.vx * dt; b.y += b.vy * dt; b.life -= dt;
      if (b.y > groundY(b.x)) { heap(b.x, 0.25, 4); b.life = 0; }
    }
    bits = bits.filter((b) => b.life > 0);
    if (bits.length > 500) bits.splice(0, bits.length - 500);
  }

  function walk(pet, dt) {
    pet.timer -= dt;
    pet.blink -= dt;
    if (pet.blink < -0.14) pet.blink = rand(2, 6);
    if (pet.timer <= 0) {
      pet.walking = !pet.walking;
      pet.timer = pet.walking ? rand(3, 8) : rand(1.5, 5);
      if (pet.walking && Math.random() < 0.4) pet.dir *= -1;
    }
    if (!pet.walking || pet.call) return;
    const half = pet.cw * pet.size * 0.45;
    if (pet.x < half) pet.dir = 1;
    if (pet.x > W - half) pet.dir = -1;
    pet.x += pet.dir * pet.speed * dt;
    pet.stride += pet.speed * dt / (8.5 * pet.size);
  }

  function moveBall(b, dt) {
    if (b.mode === "held") return;
    if (b.mode === "rest") {
      const floor = groundY(b.x) - b.r + 5;
      if (b.y < floor - 1) { b.vy += 1300 * dt; b.y = Math.min(floor, b.y + b.vy * dt); } else { b.y = floor; b.vy = 0; }
      return;
    }
    const y0 = b.y;
    b.vy += 1150 * dt;
    b.x += b.vx * dt; b.y += b.vy * dt; b.roll += b.vx * dt / b.r;
    if (b.x < -80 || b.x > W + 80) { b.gone = true; return; }
    for (const pet of pets) {
      if (Math.abs(b.x - pet.x) < pet.cw * pet.size * 0.36 + b.r * 0.6 && b.y > groundY(pet.x) - pet.ch * pet.size * 0.8) {
        burst(b); b.gone = true; pet.vy = 260; pet.hop = 1; pet.dir = Math.sign(pet.x - b.x) || 1; pet.walking = true; pet.timer = 3;
        return;
      }
    }
    for (const m of men) if (Math.abs(b.x - m.x) < m.h * 0.3 + b.r && b.y > groundY(m.x) - m.h) { grow(m, b); return; }
    for (const l of ledges) {
      const i = Math.round((b.x - l.x - l.dx) / COL);
      if (i < 0 || i >= l.tops.length || Number.isNaN(l.tops[i])) continue;
      const top = l.tops[i] + l.dy;
      if (y0 + b.r * 0.4 <= top && b.y + b.r * 0.4 > top) {
        burst(b); b.gone = true;
        for (let k = -12; k <= 12; k += 3) if (i + k >= 0 && i + k < l.tops.length && !Number.isNaN(l.tops[i + k])) settle(l, i + k, 5);
        return;
      }
    }
    if (b.y > groundY(b.x) - b.r * 0.4) { burst(b); heap(b.x, b.r * 0.3, 14); b.gone = true; }
  }

  function grow(man, ball) {
    burst(ball);
    ball.gone = true;
    man.goal = Math.min(MAX_MAN, man.goal + ball.r * 0.75);
  }

  function join(ball) {
    for (const m of men) if (Math.abs(m.x - ball.x) < m.h * 0.34 + ball.r) { grow(m, ball); return; }
    for (const o of balls) {
      if (o === ball || o.mode !== "rest" || Math.abs(o.x - ball.x) > (o.r + ball.r) * 0.95) continue;
      ball.gone = o.gone = true;
      burst({ ...o, vx: 0 });
      men.push({ x: o.x, h: 40, goal: 78 + (o.r + ball.r) * 0.55, look: Math.floor(rand(0, 4)) });
      if (men.length > 3) men.shift();
      return;
    }
  }

  /* ---------- Drawing ---------- */

  function draw() {
    c.clearRect(0, 0, W, H);
    for (const l of ledges) drawLedge(l);
    if (!paused || flakes.shown) {
      c.fillStyle = "#fff";
      // Snow passes behind the window, so its text stays readable.
      const top = ledges.find((l) => l.window), wx = top.x + top.dx - 3, wy = top.tops[0] + top.dy;
      for (const f of flakes) {
        if (f.x > wx && f.x < wx + win.offsetWidth && f.y > wy && f.y < wy + win.offsetHeight) continue;
        c.globalAlpha = f.near ? 0.95 : 0.6;
        c.beginPath(); c.arc(f.x, f.y, f.r, 0, TAU); c.fill();
      }
      c.globalAlpha = 1;
    }

    const shade = c.createLinearGradient(0, H - GROUND - 20, 0, H);
    shade.addColorStop(0, "#ffffff"); shade.addColorStop(1, "#f5f9ff");
    const rim = new Path2D();
    for (let i = 0; i < ground.length; i++) rim.lineTo(i * COL, H - ground[i]);
    c.strokeStyle = "rgb(178 203 235 / .8)"; c.lineWidth = 2; c.stroke(rim);
    rim.lineTo(W + COL * 2, H); rim.lineTo(0, H);
    c.fillStyle = shade; c.fill(rim);

    for (const m of men) {
      m.h += (m.goal - m.h) * 0.12;
      const img = image(`snowman-${m.look}`);
      if (!img.naturalWidth) continue;
      const w = m.h * img.naturalWidth / img.naturalHeight, y = groundY(m.x) + 5;
      shadow(m.x, y - 2, w * 0.42);
      c.drawImage(img, m.x - w / 2, y - m.h, w, m.h);
    }
    for (const p of pets) {
      if (!p.img.naturalWidth) continue;
      const w = p.cw * p.size, h = p.ch * p.size, cell = p.img.naturalWidth / 11;
      let k = 8;
      if (p.call > 0) k = 9;
      else if (p.walking && !paused) k = Math.floor(p.stride / TAU * 8) % 8;
      else if (p.blink < 0) k = 10;
      c.save();
      c.translate(p.x, groundY(p.x) + 9 - p.hop);
      c.scale(p.dir, 1);
      c.drawImage(p.img, k * cell, 0, cell, p.img.naturalHeight, -w / 2, -h, w, h);
      c.restore();
    }
    for (const b of balls) drawBall(b);
    c.fillStyle = "#fff"; c.strokeStyle = "rgb(150 178 216 / .55)"; c.lineWidth = 0.8;
    for (const b of bits) { c.globalAlpha = Math.min(1, b.life * 2.5); c.beginPath(); c.arc(b.x, b.y, b.r, 0, TAU); c.fill(); c.stroke(); }
    c.globalAlpha = 1;
  }

  function shadow(x, y, r) {
    c.fillStyle = "rgb(60 84 130 / .2)";
    c.beginPath(); c.ellipse(x, y, r, Math.max(3, r * 0.17), 0, 0, TAU); c.fill();
  }

  function drawBall(b) {
    if (b.mode !== "fly") shadow(b.x, groundY(b.x) + 4, b.r * 0.9);
    const g = c.createRadialGradient(b.x - b.r * 0.35, b.y - b.r * 0.45, b.r * 0.1, b.x, b.y, b.r);
    g.addColorStop(0, "#ffffff"); g.addColorStop(0.65, "#eef5ff"); g.addColorStop(1, "#c3d6f0");
    c.fillStyle = g; c.strokeStyle = "#8fa9d0"; c.lineWidth = 1.2;
    c.beginPath(); c.arc(b.x, b.y, b.r, 0, TAU); c.fill(); c.stroke();
    c.fillStyle = "rgb(150 178 216 / .45)";
    for (const [a, d, s] of [[0.4, 0.45, 0.16], [2.3, 0.5, 0.2], [4.2, 0.4, 0.14], [5.3, 0.62, 0.11]]) {
      c.beginPath(); c.arc(b.x + Math.cos(b.roll + a) * b.r * d, b.y + Math.sin(b.roll + a) * b.r * d, b.r * s, 0, TAU); c.fill();
    }
  }

  function drawLedge(l) {
    const { tops, snow } = l, n = tops.length;
    c.save();
    c.translate(l.x + l.dx, l.dy);
    for (let i = 0; i < n; i++) {
      if (Number.isNaN(tops[i]) || snow[i] < 0.3) continue;
      const from = i;
      while (i + 1 < n && !Number.isNaN(tops[i + 1]) && snow[i + 1] >= 0.3 && Math.abs(tops[i + 1] - tops[i]) < 12) i++;
      if (i - from < 2) continue;
      for (const pass of [0, 1]) {
        c.beginPath();
        c.moveTo(from * COL, tops[from] + 1.5);
        for (let k = from; k <= i; k++) c.lineTo(k * COL, tops[k] - snow[k]);
        for (let k = i; k >= from; k--) c.lineTo(k * COL, tops[k] + (pass ? 1 : 2.5) + snow[k] * (pass ? 0.12 : 0.18));
        c.closePath();
        c.fillStyle = pass ? "#fff" : "#a9c3e6";
        c.fill();
      }
    }
    c.restore();
  }

  /* ---------- Running only when there is something to show ---------- */

  const busy = () => !paused || bits.length || held || drag || balls.some((b) => b.mode === "fly" || b.vy) ||
    pets.some((p) => p.hop || p.call) || men.some((m) => m.goal - m.h > 0.5);

  function tick(now) {
    frame = 0;
    const dt = Math.min(0.04, (now - last) / 1000 || 0.016);
    last = now;
    step(dt);
    draw();
    if (visible && busy()) frame = requestAnimationFrame(tick);
  }
  function wake() {
    if (!frame && visible && W) { last = performance.now(); frame = requestAnimationFrame(tick); }
  }

  /* ---------- Pointer ---------- */

  const spot = (e) => { const r = hero.getBoundingClientRect(); return { x: e.clientX - r.left, y: e.clientY - r.top }; };
  const petAt = (p) => pets.findLast((a) => Math.abs(p.x - a.x) < a.cw * a.size * 0.4 && p.y > groundY(a.x) - a.ch * a.size * 0.85 && p.y < groundY(a.x) + 8);
  const manAt = (p) => men.findLast((m) => Math.abs(p.x - m.x) < m.h * 0.34 && p.y > groundY(m.x) - m.h && p.y < groundY(m.x) + 8);
  const ballAt = (p) => balls.findLast((b) => b.mode === "rest" && Math.hypot(p.x - b.x, p.y - b.y) < b.r + 8);
  const onSnow = (p) => p.y > groundY(p.x) - 14;

  hero.addEventListener("pointerdown", (e) => {
    if (e.button || held || drag || e.target.closest("a, button")) return;
    const p = spot(e);
    if (e.target.closest(".win-bar") && canDrag.matches) {
      drag = { x: e.clientX - winShift.x, y: e.clientY - winShift.y, id: e.pointerId };
      bar.setPointerCapture(e.pointerId);
      e.preventDefault();
      return wake();
    }
    if (e.target.closest(".win, h1, .hero-text p")) return;
    const ball = ballAt(p);
    if (!ball) {
      const pet = petAt(p);
      if (pet) { pet.call = 0.55; pet.vy = 210; pet.hop = 1; speak(pet.name); return wake(); }
      const man = manAt(p);
      if (man) { man.look = (man.look + 1) % 4; image(`snowman-${man.look}`); return wake(); }
      if (!onSnow(p)) return;
    }
    held = ball || { x: p.x, y: 0, r: 7, vx: 0, vy: 0, roll: 0 };
    if (!ball) { held.y = groundY(p.x) - held.r + 4; balls.push(held); if (balls.length > 8) balls.shift(); }
    held.mode = "held";
    held.trail = [{ ...p, t: e.timeStamp }];
    hero.setPointerCapture(e.pointerId);
    hero.classList.add("rolling");
    e.preventDefault();
    wake();
  });

  hero.addEventListener("pointermove", (e) => {
    const p = spot(e);
    if (drag) return moveWindow(e);
    if (held) return rollTo(p, e.timeStamp);
    if (e.pointerType === "mouse") {
      hero.classList.toggle("over-pet", !!(petAt(p) || manAt(p)));
      hero.classList.toggle("over-snow", onSnow(p) || !!ballAt(p));
    }
    let swept = 0;
    for (const l of ledges) swept += brush(l, p.x, p.y, 13);
    if (swept) wake();
  });

  function rollTo(p, t) {
    const b = held, dx = p.x - b.x;
    b.trail.push({ ...p, t });
    if (b.trail.length > 8) b.trail.shift();
    const floor = groundY(p.x) - b.r + 5, lifted = p.y < floor - 34;
    b.x = clamp(p.x, 0, W);
    b.y = lifted ? p.y : floor;
    b.roll += dx / b.r;
    if (!lifted) {
      b.r = Math.min(MAX_BALL, b.r + Math.abs(dx) * 0.075 * (1 - b.r / (MAX_BALL * 1.25)));
      const i = Math.round(b.x / COL), reach = Math.ceil(b.r * 0.7 / COL);
      for (let k = -reach; k <= reach; k++)
        if (i + k >= 0 && i + k < ground.length) ground[i + k] = Math.max(GROUND - 20, ground[i + k] - Math.min(2.2, Math.abs(dx) * 0.09));
    }
    wake();
  }

  function letGo(e) {
    if (drag) { drag = null; return; }
    if (!held) return;
    const b = held, now = e.timeStamp;
    const recent = b.trail.filter((s) => now - s.t < 110), from = recent[0], to = recent.at(-1);
    held = null;
    hero.classList.remove("rolling");
    b.vx = b.vy = 0;
    b.mode = "rest";
    if (b.r < 11) { burst(b); b.gone = true; return wake(); }
    if (e.type !== "pointercancel" && from && to !== from) {
      const s = Math.max(0.016, (now - from.t) / 1000);
      const vx = (to.x - from.x) / s, vy = (to.y - from.y) / s;
      if (Math.hypot(vx, vy) > 330) {
        b.mode = "fly";
        b.vx = clamp(vx, -1500, 1500) * 0.85;
        b.vy = clamp(vy, -1300, 300) - 140;
        b.y = Math.min(b.y, groundY(b.x) - b.r * 1.5);
        return wake();
      }
    }
    join(b);
    wake();
  }
  hero.addEventListener("pointerup", letGo);
  hero.addEventListener("pointercancel", letGo);

  /* The window can be moved by its title bar, and some of the snow on it slides off. */
  const canDrag = matchMedia("(min-width: 58.01rem) and (pointer: fine)");
  const markDrag = () => win.classList.toggle("can-drag", canDrag.matches);
  canDrag.addEventListener("change", markDrag);
  markDrag();

  function moveWindow(e) {
    const top = ledges.find((l) => l.window), w = win.offsetWidth;
    const homeX = top.x - 3, homeY = top.tops[0] - 1;
    const x = clamp(e.clientX - drag.x, 8 - homeX, W - w - 8 - homeX), y = clamp(e.clientY - drag.y, 84 - homeY, H - GROUND - win.offsetHeight - 24 - homeY);
    const shake = Math.hypot(x - winShift.x, y - winShift.y);
    winShift = { x, y };
    win.style.translate = `${x}px ${y}px`;
    top.dx = x; top.dy = y;
    for (let k = 0; k < Math.min(14, shake * 0.5); k++) {
      const i = Math.floor(rand(2, top.tops.length - 2));
      if (top.snow[i] < 1.5) continue;
      bits.push(bit(top.x + x + i * COL, top.tops[i] + y - top.snow[i], rand(-50, 50), rand(-50, 0)));
      for (let j = i - 3; j <= i + 3; j++) if (top.snow[j]) top.snow[j] *= 0.86;
    }
    wake();
  }

  new ResizeObserver(layout).observe(hero);
  new IntersectionObserver(([e]) => { visible = e.isIntersecting; if (visible) wake(); }).observe(hero);
  layout();

  return {
    setPaused(value) {
      paused = value;
      if (!value) flakes.shown = true;
      wake();
    },
  };
}
