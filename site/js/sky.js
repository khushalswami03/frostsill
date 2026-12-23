/* A small sketch of Frostsill's ten kinds of weather, drawn over the chosen wallpaper. */

const TAU = Math.PI * 2;
const rand = (a, b) => a + Math.random() * (b - a);
const pick = (list) => list[Math.floor(Math.random() * list.length)];
const COUNT = { snow: 150, rain: 190, storm: 260, leaves: 44, petals: 64, fireflies: 42, meteors: 5, mist: 9, cloud: 7, clear: 0 };

export function startSky() {
  const form = document.getElementById("controls");
  const scene = document.getElementById("scene");
  const canvas = document.getElementById("sky");
  const c = canvas.getContext("2d");
  let W = 0, H = 0, unit = 1, kind = "rain", strength = 1, things = [], paused = false, visible = false, frame = 0, last = 0, t = 0;
  let bolt = null, nextBolt = 2;

  function make(anywhere) {
    const depth = Math.random(), o = { x: rand(-0.1, 1.1) * W, y: anywhere ? rand(0, H) : rand(-60, -10), d: depth, p: rand(0, TAU), s: rand(0.7, 1.3) };
    if (kind === "leaves") o.color = pick(["#d9772f", "#e8a33d", "#b5472f", "#c98a3a"]);
    if (kind === "petals") o.color = pick(["#ffc9d8", "#ffb1c8", "#ffe3ea"]);
    if (kind === "fireflies") { o.x = rand(0, W); o.y = rand(H * 0.35, H * 0.95); }
    if (kind === "meteors") { o.wait = anywhere ? rand(0, 1.4) : rand(0.4, 3); o.x = rand(0.15, 1.05) * W; o.y = rand(-0.05, 0.35) * H; o.age = 0; }
    if (kind === "mist") { o.x = rand(-0.2, 1.2) * W; o.y = rand(0.45, 1.02) * H; }
    if (kind === "cloud") { o.x = rand(-0.1, 1.1) * W; o.y = rand(0, 0.24) * H; }
    return o;
  }

  function fill() {
    const area = kind === "mist" || kind === "cloud" ? 1 : Math.min(1.2, W / 800);
    things = Array.from({ length: Math.ceil(COUNT[kind] * strength * Math.max(0.45, area)) }, () => make(true));
    bolt = null; nextBolt = 1.5;
    wake();
  }

  function size() {
    const r = canvas.getBoundingClientRect(), dpr = Math.min(devicePixelRatio || 1, 2);
    if (!r.width || (r.width === W && r.height === H)) return;
    W = r.width; H = r.height; unit = Math.max(0.6, W / 900);
    canvas.width = Math.round(W * dpr); canvas.height = Math.round(H * dpr);
    c.setTransform(dpr, 0, 0, dpr, 0, 0);
    fill();
  }

  const soft = (x, y, r, rgb, a) => {
    const g = c.createRadialGradient(x, y, 0, x, y, r);
    g.addColorStop(0, `rgb(${rgb} / ${a})`); g.addColorStop(1, `rgb(${rgb} / 0)`);
    c.fillStyle = g; c.fillRect(x - r, y - r, r * 2, r * 2);
  };

  function draw(dt) {
    t += dt;
    c.clearRect(0, 0, W, H);
    if (kind === "storm") { c.fillStyle = "rgb(10 14 34 / .35)"; c.fillRect(0, 0, W, H); storm(dt); }
    if (kind === "cloud") { c.fillStyle = "rgb(60 72 104 / .22)"; c.fillRect(0, 0, W, H); }
    for (let i = 0; i < things.length; i++) {
      const o = things[i];
      let gone = false;
      if (kind === "snow") {
        o.y += (22 + o.d * 60) * unit * dt; o.x += Math.sin(t + o.p) * 12 * dt;
        c.fillStyle = `rgb(255 255 255 / ${0.5 + o.d * 0.5})`;
        c.beginPath(); c.arc(o.x, o.y, (1 + o.d * 3.2) * unit, 0, TAU); c.fill();
      } else if (kind === "rain" || kind === "storm") {
        const v = (430 + o.d * 420) * unit, slant = kind === "storm" ? 0.32 : 0.1, len = (12 + o.d * 20) * unit;
        o.y += v * dt; o.x -= v * slant * dt;
        c.strokeStyle = `rgb(214 230 255 / ${0.35 + o.d * 0.45})`; c.lineWidth = (1 + o.d * 1.3) * unit;
        c.beginPath(); c.moveTo(o.x, o.y); c.lineTo(o.x + len * slant, o.y - len); c.stroke();
      } else if (kind === "leaves" || kind === "petals") {
        const leaf = kind === "leaves", r = (leaf ? 15 : 10) * o.s * unit;
        o.y += (leaf ? 48 : 34) * (0.6 + o.d) * unit * dt; o.x += (Math.sin(t * 1.3 + o.p) * 42 + 16) * unit * dt;
        c.save(); c.translate(o.x, o.y); c.rotate(o.p + Math.sin(t * 1.5 + o.p) * 1.1); c.scale(1, 0.35 + 0.65 * Math.abs(Math.cos(t * 1.2 + o.p)));
        c.fillStyle = o.color;
        c.beginPath(); c.moveTo(-r, 0); c.quadraticCurveTo(-r * 0.1, -r * (leaf ? 0.85 : 1), r, 0); c.quadraticCurveTo(-r * 0.1, r * (leaf ? 0.85 : 1), -r, 0); c.fill();
        if (leaf) { c.strokeStyle = "rgb(70 30 14 / .5)"; c.lineWidth = unit; c.beginPath(); c.moveTo(-r * 1.3, 0); c.lineTo(r * 0.6, 0); c.stroke(); }
        c.restore();
      } else if (kind === "fireflies") {
        o.x += Math.sin(t * 0.7 + o.p) * 16 * dt; o.y += Math.cos(t * 0.9 + o.p * 2) * 13 * dt;
        const glow = 0.35 + 0.65 * Math.max(0, Math.sin(t * 1.1 + o.p));
        soft(o.x, o.y, 30 * o.s * unit, "255 220 100", glow * 0.8);
        c.fillStyle = `rgb(255 246 190 / ${glow})`; c.beginPath(); c.arc(o.x, o.y, 2.8 * unit, 0, TAU); c.fill();
      } else if (kind === "meteors") {
        if ((o.wait -= dt) > 0 && !(paused && i < 2)) continue;
        o.age += dt;
        const run = (paused ? 0.35 : o.age) * 620 * unit, x = o.x - run * 0.85, y = o.y + run * 0.5, len = 190 * o.s * unit, a = Math.max(0, 1 - o.age * 1.05);
        const g = c.createLinearGradient(x, y, x + len * 0.85, y - len * 0.5);
        g.addColorStop(0, `rgb(255 255 255 / ${a})`); g.addColorStop(1, "rgb(180 210 255 / 0)");
        c.strokeStyle = g; c.lineWidth = 3.4 * unit; c.lineCap = "round";
        c.beginPath(); c.moveTo(x, y); c.lineTo(x + len * 0.85, y - len * 0.5); c.stroke();
        gone = o.age > 1;
      } else if (kind === "mist") {
        o.x += (6 + o.d * 12) * unit * dt;
        c.save(); c.translate(o.x, o.y); c.scale(2.6, 1); soft(0, 0, 150 * o.s * unit, "226 236 248", 0.42); c.restore();
        if (o.x > W + 420 * unit) o.x = -420 * unit;
      } else if (kind === "cloud") {
        o.x += (4 + o.d * 9) * unit * dt;
        for (const [dx, dy, r] of [[-80, 10, 62], [-30, -14, 80], [34, -6, 74], [88, 14, 56]]) soft(o.x + dx * unit * o.s, o.y + dy * unit, r * 1.35 * unit * o.s, "232 239 250", 0.55);
        if (o.x > W + 220 * unit) o.x = -220 * unit;
      }
      if (gone || o.y > H + 30 || (kind !== "mist" && kind !== "cloud" && o.x < -0.25 * W)) things[i] = make(false);
    }
  }

  // One slow glow every several seconds, never a flicker.
  function storm(dt) {
    if ((nextBolt -= dt) <= 0) {
      nextBolt = rand(6, 10) / Math.sqrt(strength);
      let x = rand(0.15, 0.85) * W, y = 0;
      bolt = { life: 1, path: [[x, y]] };
      while (y < H * 0.55) { x += rand(-26, 26) * unit; y += rand(14, 34) * unit; bolt.path.push([x, y]); }
    }
    if (!bolt) return;
    bolt.life -= dt * 1.3;
    if (bolt.life <= 0) { bolt = null; return; }
    c.fillStyle = `rgb(190 205 255 / ${bolt.life * 0.16})`; c.fillRect(0, 0, W, H);
    c.strokeStyle = `rgb(240 244 255 / ${bolt.life})`; c.lineWidth = 2.2 * unit; c.lineJoin = "round";
    c.beginPath(); for (const [x, y] of bolt.path) c.lineTo(x, y); c.stroke();
  }

  function tick(now) {
    frame = 0;
    const dt = paused ? 0 : Math.min(0.04, (now - last) / 1000);
    last = now;
    draw(dt);
    if (visible && !paused) frame = requestAnimationFrame(tick);
  }
  function wake() {
    if (!frame && visible && W) { last = performance.now(); frame = requestAnimationFrame(tick); }
  }

  form.addEventListener("change", (e) => {
    const { name, value } = e.target;
    if (name === "weather") { kind = value; fill(); }
    if (name === "strength") { strength = Number(value); fill(); }
    if (name === "scene") { scene.src = `img/scene-${value}.webp`; scene.alt = e.target.dataset.about; }
  });
  form.addEventListener("submit", (e) => e.preventDefault());

  // A browser may restore an earlier choice when the page is reopened.
  const chosen = new FormData(form);
  kind = chosen.get("weather") || kind;
  strength = Number(chosen.get("strength")) || 1;
  if (chosen.get("scene") && !scene.src.includes(chosen.get("scene"))) {
    scene.src = `img/scene-${chosen.get("scene")}.webp`;
    scene.alt = form.querySelector('[name="scene"]:checked').dataset.about;
  }

  new ResizeObserver(size).observe(canvas);
  new IntersectionObserver(([e]) => { visible = e.isIntersecting; if (visible) { size(); wake(); } }, { rootMargin: "120px" }).observe(canvas);

  return { setPaused(value) { paused = value; wake(); } };
}
