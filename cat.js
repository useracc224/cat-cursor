// Chooses a CatPose for each behaviour, blends between them, and records the drawing for Cat.swift to replay.
"use strict";
const { merge, lerp, wrap, DEG } = CatPose, C = CatClips.clips, TAU = Math.PI * 2, sin = Math.sin, cos = Math.cos;
const clamp = (v, a, b) => Math.min(Math.max(v, a), b), frac = v => v - Math.floor(v);

// ---- canvas stand-in: applies transforms itself and writes flat opcodes
const ops = new Float64Array(120000);
const colours = new Map();
function colour(s) {
  let c = colours.get(s);
  if (!c) {
    if (s[0] === "#") {
      const h = s.length === 4 ? [...s.slice(1)].map(d => d + d).join("") : s.slice(1);
      c = [0, 2, 4].map(i => parseInt(h.substr(i, 2), 16) / 255).concat(1);
    } else {
      const v = s.match(/[\d.]+/g).map(Number);
      c = [v[0] / 255, v[1] / 255, v[2] / 255, v[3] ?? 1];
    }
    colours.set(s, c);
  }
  return c;
}
const ctx = {
  n: 0, m: [1, 0, 0, 1, 0, 0], stack: [],
  fillStyle: "#000", strokeStyle: "#000", lineWidth: 1, globalAlpha: 1, lineCap: "butt", lineJoin: "miter",
  put(...v) { for (const x of v) ops[this.n++] = x; },
  pt(x, y) { const m = this.m; ops[this.n++] = m[0] * x + m[2] * y + m[4]; ops[this.n++] = m[1] * x + m[3] * y + m[5]; },
  save() { this.stack.push([this.m, this.fillStyle, this.strokeStyle, this.lineWidth, this.globalAlpha, this.lineCap, this.lineJoin]); },
  restore() { [this.m, this.fillStyle, this.strokeStyle, this.lineWidth, this.globalAlpha, this.lineCap, this.lineJoin] = this.stack.pop(); },
  transform(a, b, c, d, e, f) {
    const m = this.m;
    this.m = [m[0] * a + m[2] * b, m[1] * a + m[3] * b, m[0] * c + m[2] * d, m[1] * c + m[3] * d, m[0] * e + m[2] * f + m[4], m[1] * e + m[3] * f + m[5]];
  },
  translate(x, y) { this.transform(1, 0, 0, 1, x, y); },
  scale(x, y) { this.transform(x, 0, 0, y, 0, 0); },
  rotate(a) { this.transform(cos(a), sin(a), -sin(a), cos(a), 0, 0); },
  getTransform() { const [a, b, c, d, e, f] = this.m; return { a, b, c, d, e, f }; },
  beginPath() { ops[this.n++] = 0; },
  moveTo(x, y) { ops[this.n++] = 1; this.pt(x, y); },
  lineTo(x, y) { ops[this.n++] = 2; this.pt(x, y); },
  quadraticCurveTo(a, b, x, y) { ops[this.n++] = 3; this.pt(a, b); this.pt(x, y); },
  bezierCurveTo(a, b, c, d, x, y) { ops[this.n++] = 4; this.pt(a, b); this.pt(c, d); this.pt(x, y); },
  arc(x, y, r, a, b) {
    const n = Math.max(6, Math.ceil(Math.abs(b - a) * 5));
    // Joins to the current point like a canvas does; the author's code always starts a path before an arc.
    for (let i = 0; i <= n; i++) { ops[this.n++] = i ? 2 : 1; const t = a + (b - a) * i / n; this.pt(x + r * cos(t), y + r * sin(t)); }
  },
  closePath() { ops[this.n++] = 5; },
  fill() { const c = colour(this.fillStyle); this.put(6, c[0], c[1], c[2], c[3] * this.globalAlpha); },
  stroke() {
    const c = colour(this.strokeStyle), m = this.m;
    this.put(7, c[0], c[1], c[2], c[3] * this.globalAlpha, this.lineWidth * Math.hypot(m[0], m[1]), this.lineCap === "round" ? 1 : 0);
  },
  clip() { throw new Error("clip is only needed by patterned coats"); }
};

// ---- poses. Units are the author's: x is the cat's left, y up, z forward; about 90 tall.
let clock = 0, gait = 0, arm = 10.5;
const front = (p, l, r = l) => { Object.assign(p.legFL, l); Object.assign(p.legFR, { ...r, x: -r.x }); return p; };
const back = (p, l, r = l) => { Object.assign(p.legBL, l); Object.assign(p.legBR, { ...r, x: -r.x }); return p; };
const sit = (u = frac(clock / 4)) => C.sit.pose(u, 0);
const ears = (p, pitch, splay) => { for (const e of [p.earL, p.earR]) { e.pitch += pitch; e.splay += splay; } return p; };
const blinking = () => frac(clock / 3.7) > 0.96;
const loaf = (u, shut = blinking()) => { const p = C.lieDown.pose(u, 0); p.fx.zzz = 0; p.eyes.open = shut ? 0.05 : 0.9; return p; };
const swish = (p, rate, much) => { p.tail.wave = much; p.tail.phase = clock * rate; return p; };
const strike = (clip, t) => {
  const p = C[clip].pose(Math.min(t / 0.42, C[clip].hit), 0), fade = clamp(1 - (t - 0.17) / 0.25, 0, 1);
  p.fx.impactL *= fade; p.fx.impactR *= fade;
  return p;
};
/// Teeth-gritted look while an edge is moving.
const strain = (p, e) => {
  if (Math.abs(e) > 0.35) { p.eyes.open = 0.35; p.head.roll += sin(clock * 40) * 0.03; ears(p, 0.35, 0.5); p.mouth.open = 0.12; }
  return p;
};

/// On its hind legs.
const upright = (bob = 0) => {
  const p = C.idle.pose(0, 0);
  merge(p, {
    pelvis: { y: 27 + bob, z: -3 }, chest: { y: 46 + bob, z: 0 }, head: { y: 63 + bob, z: 6, pitch: -0.05, yaw: 0 },
    tail: { lift: 10 * DEG, curlUp: 70 * DEG }
  });
  return back(p, { x: 12, y: 0, z: 0, curl: 0 });
};
const swat = u => {
  const a = sin(u * TAU), p = upright(Math.abs(a) * 2);
  Object.assign(p.legFL, { x: 27, y: 80 + 11 * a, z: 12, curl: 0 }); Object.assign(p.legFR, { x: -27, y: 80 - 11 * a, z: 12, curl: 0 });
  p.head.pitch = -0.4; p.head.roll = a * 0.08; p.eyes.open = 1.15;
  return p;
};

const fidgets = {
  meerkat: u => {
    const p = front(upright(1), { x: 6, y: 36, z: 15, curl: 0.6 });
    p.head.yaw = sin(u * TAU) * 1; p.head.pitch = -0.1; p.eyes.open = 1.15;
    return p;
  },
  dance: u => {
    const a = u * TAU, s = sin(a), p = upright(Math.abs(s) * 4);
    p.root.roll = s * 0.16; p.head.roll = -s * 0.2; p.eyes.happy = 1; p.tail.side = s * 0.6;
    Object.assign(p.legFL, { x: 24, y: 66 + 12 * s, z: 10, curl: 0 }); Object.assign(p.legFR, { x: -24, y: 66 - 12 * s, z: 10, curl: 0 });
    return back(p, { x: 12, y: Math.max(0, s) * 9, z: 2, curl: 0 }, { x: 12, y: Math.max(0, -s) * 9, z: 2, curl: 0 });
  },
  beg: u => {
    const s = sin(u * TAU), p = front(sit(0), { x: 6, y: 34 + 3 * s, z: 25, curl: 0.5 });
    p.head.pitch = -0.2; p.head.roll = 0.14; p.eyes.open = 1.2; p.tail.wave = 0.4; p.tail.phase = u * TAU;
    return ears(p, 0.15, 0.25);
  },
  sharpen: u => {
    const s = sin(u * TAU), p = C.stretch.pose(0.3, 0);
    Object.assign(p.legFL, { x: 9, y: Math.max(0, cos(u * TAU)) * 5, z: 30 + 7 * s, curl: 0 }); Object.assign(p.legFR, { x: -9, y: Math.max(0, -cos(u * TAU)) * 5, z: 30 - 7 * s, curl: 0 });
    p.chest.x += s * 1.5; p.head.roll += s * 0.05; p.eyes.happy = 1; p.tail.wave = 0.3; p.tail.phase = u * TAU;
    return p;
  },
  belly: u => {
    const s = sin(u * TAU), p = C.spinFall.pose(0.66, 0);
    p.fx.stars = 0; p.eyes.dizzy = 0; p.eyes.happy = 1; p.root.roll += s * 0.06;
    for (const [leg, k] of [[p.legFL, s], [p.legFR, -s], [p.legBL, -s], [p.legBR, s]]) leg.z += k * 3;
    return p;
  },
  eat: u => {
    const s = sin(u * TAU), p = C.idle.pose(0, 0);
    merge(p, { chest: { y: 17, z: 12 }, head: { y: 22 + 2.5 * s, z: 31, pitch: 0.5, yaw: 0 }, eyes: { open: 0.05 }, mouth: { open: 0.2 + 0.2 * s } });
    return front(p, { x: 13, y: 0, z: 16, curl: 0 });
  },
  boxed: u => { // sits, looks about, ducks and pops up again
    const p = sit(0), duck = clamp(Math.min((u - 0.55) / 0.06, (0.85 - u) / 0.05), 0, 1);
    p.root.y += 6 - 62 * duck; p.head.yaw += sin(clamp(u / 0.5, 0, 1) * TAU) * 0.7; p.eyes.open = 1.1; p.shadow.alpha = 0;
    return p;
  },
  // Feelings. Each has an outline of its own, so that it reads at a glance; `views` says from which side it is seen.
  ponder: u => { // chin on a paw, eyes up
    const s = sin(u * TAU), p = sit(0);
    Object.assign(p.legFR, { x: -17, y: 41 + s * 0.6, z: 21, curl: 0.2 });
    merge(p, { head: { yaw: 0.1, pitch: -0.12, roll: 0.24 + s * 0.03 }, eyes: { lookX: 0.6, lookY: 0.9 } });
    p.tail.wave = 0.3; p.tail.phase = u * TAU;
    return p;
  },
  joy: u => { // jumps with both arms up
    const h = Math.abs(sin(u * TAU)), p = upright(2 * h);
    p.root.y += 13 * h; p.head.pitch = -0.28; p.head.roll = sin(u * TAU) * 0.1; p.mouth.open = 0.8; p.tail.side = sin(u * TAU) * 0.5; p.shadow.scale = 1 - 0.25 * h;
    front(p, { x: 27, y: 78 + 8 * h, z: 8, curl: 0 });
    return back(p, { x: 12 + 3 * h, y: -3 * h, z: -4 * h, curl: 0.3 * h });
  },
  cry: u => { // slumped, wailing at the ceiling
    const s = sin(u * TAU), p = sit(0);
    p.chest.y -= 4 - s * 0.8; merge(p, { head: { y: p.head.y - 5 + s, yaw: 0, pitch: -0.3, roll: sin(u * TAU * 2) * 0.04 } });
    p.mouth.open = 0.85 + 0.15 * s;
    return ears(front(p, { x: 11, y: 0, z: 17, curl: 0 }), 0.5, 0.75);
  },
  starry: u => { // up on its toes, paws clasped under the chin
    const s = sin(u * TAU), p = front(sit(0), { x: 4, y: 37 + s, z: 26, curl: 0.4 });
    p.root.y += Math.abs(s) * 2; p.root.pitch = 0.1; p.chest.y += 3; p.head.y += 4; p.head.yaw = 0; p.head.pitch = -0.16; p.head.roll = s * 0.08; p.mouth.open = 0.4;
    Object.assign(p.tail, { lift: 0.5, curlUp: 0.9, side: 0.9 + s * 0.35, ground: 0 });
    return ears(p, -0.1, -0.1);
  },
  love: u => { // kneads the floor, tail up in a hook
    const s = sin(u * TAU), p = C.idle.pose(0, 0);
    merge(p, { chest: { x: s * 1.2, y: 22 }, head: { x: s * 2, y: 44, z: 23, yaw: 0.35, pitch: 0.02, roll: s * 0.16 }, tail: { lift: 85 * DEG, curlUp: -10 * DEG, curlSide: 1.6, side: s * 0.2 } });
    return front(p, { x: 8, y: Math.max(0, s) * 11, z: 24, curl: Math.max(0, s) * 0.6 }, { x: 8, y: Math.max(0, -s) * 11, z: 24, curl: Math.max(0, -s) * 0.6 });
  },
  shock: u => { // back arched, on tiptoe, every hair on end
    const p = C.idle.pose(0, 0);
    p.root.x += sin(u * TAU) * 0.9;
    merge(p, { pelvis: { y: 34, z: -13 }, chest: { y: 33, z: 10 }, head: { y: 43, z: 33, yaw: 0.6, pitch: 0 }, tail: { lift: 82 * DEG, curlUp: 12 * DEG }, mouth: { open: 0.4 } });
    front(p, { x: 6, y: 0, z: 17, curl: 0 });
    return ears(back(p, { x: 6, y: 0, z: -20, curl: 0 }), 0.35, 0.45);
  },
  speechless: u => { // sits like a person who has given up
    const s = sin(u * TAU), p = C.idle.pose(0, 0);
    merge(p, { pelvis: { y: 13, z: -6 }, chest: { y: 31 + s * 0.6, z: -11 }, head: { y: 51 + s, z: -2, yaw: 0, pitch: 0.12, roll: 0.06 }, tail: { lift: 0, side: 1.1, curlUp: 0 } });
    front(p, { x: 17, y: 6, z: 3, curl: 0.6 });
    return ears(back(p, { x: 15, y: 4, z: 22, curl: 0 }), 0.15, 0.5);
  },
  melt: u => { // a puddle
    const s = sin(u * TAU), p = C.idle.pose(0, 0);
    merge(p, { pelvis: { y: 9, z: -17 }, chest: { y: 8 + s * 0.5, z: 7 }, head: { y: 15 + s * 0.6, z: 25, yaw: 0, pitch: 0.02, roll: 0.05 }, tail: { lift: -0.2, side: 1.3, curlUp: 0, curlSide: 0.7 } });
    front(p, { x: 25, y: 0, z: 26, curl: 0 });
    return ears(back(p, { x: 25, y: 0, z: -26, curl: 0 }), 0.3, 0.85);
  },
  fired: u => { // crouched, hissing, a paw ready to strike
    const s = sin(u * TAU), p = C.idle.pose(0, 0);
    merge(p, { pelvis: { y: 28, z: -13 }, chest: { y: 19, z: 10 }, head: { x: s * 0.6, y: 37, z: 24, yaw: 0.35, pitch: 0.05 }, mouth: { open: 0.7 }, tail: { lift: 55 * DEG, curlUp: 40 * DEG, wave: 0.6, phase: u * TAU } });
    front(p, { x: 11, y: 0, z: 20, curl: 0 }, { x: 19, y: 25 + 4 * s, z: 31, curl: 0 });
    return ears(p, 0.55, 0.7);
  },
  shy: u => { // hides behind its paws, then peeks
    const s = sin(u * TAU), hide = clamp(0.5 + 1.6 * s, 0, 1), p = front(sit(0), { x: 10 - 2 * hide, y: 39 + 13 * hide, z: 30, curl: 0.1 });
    merge(p, { head: { yaw: 0, pitch: 0.12, roll: 0.14 } }); p.root.roll = sin(u * TAU * 2) * 0.03;
    return ears(p, 0.25, 0.45);
  },
  sulk: u => { // turns its back, thumps its tail and glances round
    const p = sit(0), glance = clamp(sin(u * TAU) * 2 - 0.6, 0, 1), beat = Math.max(0, sin(u * TAU * 4));
    p.chest.y -= 2; merge(p, { head: { y: p.head.y - 3, yaw: 1.55 * glance, pitch: 0.05 } });
    Object.assign(p.tail, { lift: 0.1 + beat * 0.5, side: -0.7, curlUp: 0.2, curlSide: 0, ground: 1 - beat });
    return ears(p, 0.35, 0.5);
  },
  boxNap: u => { const p = C.sleep.pose(u, 0); p.root.y += 32; p.shadow.alpha = 0; return p; },
  look: t => { const p = sit(0); p.head.yaw += sin(t * 2.6) * 0.75; p.head.roll += sin(t * 2.6) * 0.12; p.eyes.open = 1; return p; },
  groom: t => {
    const p = sit(0), lick = sin(t * 11);
    Object.assign(p.legFR, { x: -17, y: 38 + lick * 3, z: 27, curl: 0.5 });
    merge(p, { head: { yaw: -0.15, pitch: 0.22 + lick * 0.09, roll: -0.16 }, eyes: { open: 0.05 }, mouth: { open: 0.15 + 0.1 * lick } });
    return p;
  },
  scratch: t => {
    const p = sit(0), k = sin(t * 34);
    Object.assign(p.legBL, { x: 36, y: 31 + k * 5, z: 4, curl: 0.2 });
    merge(p, { head: { yaw: 0.1, pitch: 0.1, roll: -0.42 + k * 0.03 }, eyes: { happy: 1 } });
    p.pelvis.x -= 3;
    return p;
  },
  stalk: t => { // chest on the floor, rump up and wiggling
    const k = sin(t * 22), p = C.idle.pose(0, 0);
    merge(p, {
      pelvis: { x: k * 2.5, y: 25, z: -14 }, chest: { y: 14, z: 13 }, head: { y: 29, z: 27, pitch: -0.05, yaw: 0 },
      tail: { lift: 0.25, curlUp: 0.3, wave: 0.3, phase: t * 22 }, eyes: { open: 1.15 }
    });
    front(p, { x: 9, y: 0, z: 27, curl: 0 });
    return ears(p, 0.1, -0.05);
  },
  tail: u => { // after its own tail
    const p = C.run.pose(u, 0);
    p.head.yaw += 0.95; p.head.x += 7; p.head.z -= 6; p.head.roll += 0.15; p.tail.side = 1.1; p.tail.curlSide = 1;
    return p;
  },
  yarn: t => {
    const p = C.pawLeft.pose(Math.min(t / 0.5, 1), 0);
    p.fx.impactL = 0; p.head.pitch += 0.12; p.tail.wave = 0.3; p.tail.phase = t / 1.4 * TAU;
    return p;
  }
};

// Loops, cut into a fixed number of cells so each picture is drawn once and then reused.
// n: cells, at: where in the loop it is now (0...1), pose: the pose there.
const loops = {
  sit: { n: 40, at: () => frac(clock / 4), pose: u => C.sit.pose(u, 0) },
  walk: { n: 16, at: () => gait, pose: u => C.walk.pose(u, 0) },
  run: { n: 12, at: () => gait, pose: u => C.run.pose(u, 0) },
  sleep: { n: 36, at: t => frac(t / 3.6), pose: u => C.sleep.pose(u, 0) },
  roll: { n: 16, at: t => frac(t / 0.64), pose: u => C.roll.pose(u, 0) },
  leftPaw: { n: 14, at: t => t / 0.46, pose: u => strike("pawLeft", u * 0.46) },
  rightPaw: { n: 14, at: t => t / 0.46, pose: u => strike("pawRight", u * 0.46) },
  bothPaws: { n: 14, at: t => t / 0.46, pose: u => strike("pawBoth", u * 0.46) },
  look: { n: 36, at: t => frac(t * 2.6 / TAU), pose: u => fidgets.look(u * TAU / 2.6) },
  groom: { n: 11, at: t => frac(t * 11 / TAU), pose: u => fidgets.groom(u * TAU / 11) },
  scratch: { n: 6, at: t => frac(t * 34 / TAU), pose: u => fidgets.scratch(u * TAU / 34) },
  stalk: { n: 6, at: t => frac(t * 22 / TAU), pose: u => fidgets.stalk(u * TAU / 22) },
  tail: { n: 12, at: () => gait, pose: u => fidgets.tail(u) },
  yarn: { n: 28, at: t => frac(t / 1.4), pose: u => fidgets.yarn(u * 1.4) },
  meerkat: { n: 32, at: t => frac(t / 4), pose: u => fidgets.meerkat(u) },
  dance: { n: 24, at: t => frac(t / 1.2), pose: u => fidgets.dance(u) },
  beg: { n: 12, at: t => frac(t / 0.6), pose: u => fidgets.beg(u) },
  sharpen: { n: 12, at: t => frac(t / 0.5), pose: u => fidgets.sharpen(u) },
  belly: { n: 24, at: t => frac(t / 1.6), pose: u => fidgets.belly(u) },
  eat: { n: 8, at: t => frac(t / 0.4), pose: u => fidgets.eat(u) },
  joy: { n: 12, at: t => frac(t / 0.5), pose: u => fidgets.joy(u) },
  cry: { n: 24, t: 1 / 0.9, at: t => frac(t * 0.9), pose: u => fidgets.cry(u) }, // the tears fall in step
  starry: { n: 32, at: t => frac(t / 1.6), pose: u => fidgets.starry(frac(u * 2)) },
  love: { n: 24, at: t => frac(t / 1.2), pose: u => fidgets.love(u) },
  shock: { n: 4, at: t => frac(t / 0.2), pose: u => fidgets.shock(u) },
  speechless: { n: 24, at: t => frac(t / 2.4), pose: u => fidgets.speechless(u) },
  melt: { n: 24, at: t => frac(t / 2.4), pose: u => fidgets.melt(u) },
  fired: { n: 12, at: t => frac(t / 0.5), pose: u => fidgets.fired(u) },
  shy: { n: 24, at: t => frac(t / 2.4), pose: u => fidgets.shy(u) },
  sulk: { n: 48, at: t => frac(t / 3.2), pose: u => fidgets.sulk(u) },
  ponder: { n: 16, at: t => frac(t / 3), pose: u => fidgets.ponder(u) },
  boxed: { n: 60, at: t => frac(t / 4.5), pose: u => fidgets.boxed(u) },
  boxNap: { n: 36, at: t => frac(t / 3.6), pose: u => fidgets.boxNap(u) },
  butterfly: { n: 40, at: t => frac(t / 2), pose: u => swat(frac(u * 4)) },
  reach: { n: 10, at: t => frac(t / 0.5), pose: swat },
  resting: { n: 2, at: () => blinking() ? 0.5 : 0, pose: u => loaf(0.86, u > 0) }
};
const turns = 16; // directions a looping cat can face

const poses = {
  lie: t => loaf(0.5 + 0.36 * clamp(t / 0.9, 0, 1)),
  yawn: t => {
    const p = loaf(0.86), k = sin(clamp(t / 1.4, 0, 1) * Math.PI);
    p.mouth.open = k; p.head.pitch -= 0.45 * k; p.head.y += 6 * k; p.eyes.open = 0.9 - 0.85 * k;
    return ears(p, 0.3 * k, 0.3 * k);
  },
  jump: (t, e) => { // e: 1 going up, -1 coming down
    const p = C.run.pose(0.25, 0);
    p.chest.y += 6 + 9 * e; p.head.y += 7 + 11 * e; p.pelvis.y += 4 - 7 * e; p.shadow.alpha = 0; p.tail.lift = 0.3 - 0.4 * e;
    front(p, { x: 7.5, y: 12 + 14 * e, z: 34, curl: 0.15 });
    back(p, { x: 9, y: 8 - 8 * e, z: -32, curl: 0.3 });
    return p;
  },
  flip: t => { const p = C.roll.pose(clamp(t / 0.7, 0, 0.999), 0); p.shadow.alpha = 0; return p; },
  slip: t => { // flat on its belly, legs everywhere
    const p = C.idle.pose(0, 0), k = clamp(t / 0.12, 0, 1), s = sin(t * 30) * Math.max(0, 1 - t / 0.6);
    merge(p, { pelvis: { y: 25 - 14 * k, z: -14 }, chest: { y: 27 - 16 * k, z: 12 }, head: { y: 50 - 22 * k, z: 24, pitch: -0.1, yaw: 0, roll: s * 0.12 }, tail: { lift: 0.9 }, eyes: { open: 1.2 } });
    front(p, { x: 10 + 17 * k, y: 2, z: 17 + 9 * k + 3 * s, curl: 0 });
    back(p, { x: 10 + 17 * k, y: 2, z: -17 - 7 * k - 3 * s, curl: 0 });
    return ears(p, 0.2, 0.5);
  },
  sneeze: t => {
    const p = sit(0), up = clamp(t / 0.8, 0, 1) * (t < 0.95 ? 1 : 0), out = t < 0.95 ? 0 : Math.max(0, 1 - (t - 0.95) / 0.5);
    p.head.pitch += -0.4 * up + 0.6 * out; p.head.y += 4 * up - 11 * out; p.head.z += 7 * out; p.chest.y -= 4 * out;
    p.eyes.open = 1 - 0.95 * Math.max(up, out); p.mouth.open = 0.35 * up + 0.8 * out;
    return ears(p, 0.4 * out, 0.4 * out + 0.2 * up);
  },
  scruff: (t, e, sway) => { // held by the neck: limp, hind legs and tail curled up like a carried kitten
    const p = C.idle.pose(0, 0), k = sin(t * 3), lag = sway * 6;
    merge(p, {
      root: { roll: sway * 0.5 + k * 0.03 }, pelvis: { y: 19, z: 3 }, chest: { y: 40, z: 0 }, head: { y: 56, z: 12, pitch: 0.08, yaw: 0.45, roll: -sway * 0.2 },
      tail: { lift: -75 * DEG, curlUp: -150 * DEG, ground: 0 }, shadow: { alpha: 0 }, eyes: { open: 1.15 }
    });
    front(p, { x: 10 + lag, y: 31 + k * 1.5, z: 27, curl: 1 }, { x: 10 - lag, y: 23 - k * 1.5, z: 25, curl: 1 });
    back(p, { x: 10 + lag, y: 8 + k * 1.5, z: 25, curl: 0.5 }, { x: 10 - lag, y: 3 - k * 1.5, z: 23, curl: 0.5 });
    return ears(p, 0.35, 0.3);
  },
  stretch: t => C.wake.pose(clamp(0.18 + t / 1.3 * 0.58, 0, 0.76), 0),
  meow: t => C.meow.pose(clamp(t / 1.1, 0, 1), 0),
  purr: t => C.purr360.pose(clamp(t / 2.6, 0, 1), 0),
  dizzy: t => C.spinFall.pose(clamp(t / 3.6, 0, 1), 0),
  annoyed: () => { const p = swish(sit(), 14, 0.5); merge(p, { head: { yaw: 0.15, pitch: 0.16, roll: 0 }, eyes: { open: 0.38 } }); return ears(p, 0.5, 0.7); },
  startled: t => {
    const p = C.idle.pose(0, 0), hop = sin(clamp(t / 0.3, 0, 1) * Math.PI);
    p.root.y += 12 * hop; p.pelvis.y += 6; p.chest.y += 4; p.head.y += 5; p.eyes.open = 1.15; p.tail.lift = 80 * DEG; p.tail.curlUp = 0;
    return ears(p, -0.15, -0.1);
  },
  phew: t => {
    const p = sit(), pant = sin(t * 18);
    merge(p, { head: { pitch: 0.12, roll: 0.05 }, eyes: { open: 0.05 }, mouth: { open: 0.55 + 0.25 * pant } });
    p.chest.y -= 2 - pant * 0.6; p.head.y -= 4 - pant;
    return ears(p, 0.2, 0.3);
  },
  proud: t => {
    const p = swish(sit(), 9, 0.25);
    merge(p, { head: { pitch: -0.2, roll: 0.12 + sin(t * 6) * 0.06 }, eyes: { happy: 1 } });
    p.chest.y += 2; p.head.y += 3;
    return p;
  },
  tug: (t, e) => {
    const pull = Math.max(0, -e), push = Math.max(0, e), k = pull + push, g = gait * TAU, p = C.idle.pose(0, 0);
    merge(p, {
      pelvis: { y: 20 - 3 * pull + 2 * push, z: -10 - 8 * pull - 6 * push },
      chest: { y: 38 - 1 * pull - 5 * push, z: 1 - 11 * pull + 5 * push },
      head: { y: 62 - 2 * pull - 8 * push, z: 7 - 14 * pull + 6 * push, pitch: -0.12 * pull + 0.22 * push, yaw: 0 },
      tail: { lift: 15 * DEG, curlUp: 60 * DEG }
    });
    front(p, { x: 7, y: 42, z: 36, curl: 0 });
    const foot = (s) => ({ x: 10, y: Math.max(0, cos(g) * s) * 6 * k, z: -4 + 12 * pull - 20 * push + sin(g) * s * 9 * k, curl: 0 });
    return strain(back(p, foot(1), foot(-1)), e);
  },
  hang: (t, e, sway) => {
    const kick = sin(clock * 13) * Math.abs(e), p = C.idle.pose(0, 0);
    merge(p, {
      root: { roll: sway * 0.2 }, pelvis: { y: 29, z: -2 }, chest: { y: 48, z: 0 }, head: { y: 64, z: 6, pitch: -0.12, yaw: 0, roll: -sway * 0.15 },
      tail: { lift: -50 * DEG, curlUp: 80 * DEG, ground: 0, side: 0.5 }, shadow: { alpha: 0 }
    });
    front(p, { x: 29, y: 92, z: 3, curl: 0 });
    return strain(back(p, { x: 12, y: 2 + kick * 6, z: 2 + kick * 5, curl: 0.4 }, { x: 12, y: 2 - kick * 6, z: 2 - kick * 5, curl: 0.4 }), e);
  },
  perch: (t, e) => {
    const heave = sin(clock * 13) * Math.abs(e), p = C.stretch.pose(0.3, 0);
    p.pelvis.y += 1 + heave * 2; p.chest.y += 6 * Math.abs(e); p.head.y += 5 * Math.abs(e) + heave; p.head.pitch += 0.2; p.shadow.alpha = 0;
    return strain(p, e);
  },
  carry: (t, e, sway) => {
    const g = gait * TAU, s = sin(g), c = cos(g), bob = Math.abs(s) * 2, p = C.idle.pose(0, 0);
    merge(p, {
      root: { roll: sway * 0.12 }, pelvis: { y: 27 + bob, z: -3 }, chest: { y: 46 + bob, z: 0 }, head: { y: 63 + bob, z: 6, pitch: -0.2, yaw: 0 },
      tail: { lift: 10 * DEG, curlUp: 70 * DEG }
    });
    front(p, { x: 31, y: 94, z: 3, curl: 0 });
    return back(p, { x: 12, y: Math.max(0, c) * 8, z: s * 11, curl: 0 }, { x: 12, y: Math.max(0, -c) * 8, z: -s * 11, curl: 0 });
  }
};
// Poses that hold on to something: arm length, and where the paws must be on screen (units from the feet, y up).
const holds = { tug: 16, hang: 18.5, carry: 18.5, butterfly: 16, reach: 16, dance: 14, joy: 16, shy: 14 };
// Poses with a side they are always seen from: how far they are turned from the viewer.
const views = { joy: 0.39, cry: 0.39, starry: 0.39, love: 0.79, shock: 1.18, speechless: 0.39, melt: 0.39, fired: 0.79, shy: 0.39, sulk: 2.75, ponder: 0.39, scruff: 0.9 };
/// The same pose, left and right swapped. The poses in `views` are made for a cat that faces left.
const mirror = p => {
  for (const [l, r] of [["legFL", "legFR"], ["legBL", "legBR"], ["earL", "earR"]]) [p[l], p[r]] = [p[r], p[l]];
  for (const part of Object.values(p)) for (const k of ["x", "yaw", "roll", "side", "curlSide", "wave", "lookX"]) if (k in part) part[k] = -part[k];
  return p;
};
// Fur on end: how much, by pose.
const fluff = { shock: 1, fired: 0.85 };
let fur = 0, arch = 0;
/// A point on the fold of skin the cat is held by: u is 0 inside the neck, 1 at the fingers.
const fold = (o, yaw, u) => {
  const { head: h, headAxes: { y } } = o, back = 11 + 17 * u, up = 5 + 10 * u;
  return { x: h.x - sin(yaw) * back + y.x * up, y: h.y + y.y * up, z: h.z - cos(yaw) * back + y.z * up };
};
/// Extra lumps of body: the arched back and the raised fur, and the fold of skin the cat is held by.
CatRig.ANIMALS.cat.lumps = (o, q) => {
  const k = blend * blend * (3 - 2 * blend), add = (a, b, t) => ({ x: a.x + b.x * t, y: a.y + b.y * t, z: a.z + b.z * t });
  if (name === "scruff") return [[0, 0.35, 0.7, 1].map(u => ({ p: fold(o, q.root.yaw, u * k), r: 11 - 7.5 * u, free: true }))];
  if (!fur) return [];
  const up = { x: 0, y: 1, z: 0 }, all = [];
  const spike = (p, way, r) => all.push([0, 0.5, 1].map(u => ({ p: add(p, way, fur * r * (0.4 + 1.3 * u * fur)), r: r * (0.62 - 0.45 * u), free: true })));
  if (arch) {
    const along = { x: o.chest.x - o.pelvis.x, y: o.chest.y - o.pelvis.y, z: o.chest.z - o.pelvis.z }, back = u => add(add(o.pelvis, along, u), up, 19 * arch * sin(u * Math.PI));
    all.push([0, 0.2, 0.35, 0.5, 0.65, 0.8, 1].map(u => ({ p: back(u), r: 10, free: true })));
    for (const u of [0.1, 0.3, 0.5, 0.7, 0.9]) spike(back(u), { x: along.x * (u - 0.5) * 0.05, y: 1, z: along.z * (u - 0.5) * 0.05 }, 11);
  }
  for (let i = 2; i < o.tail.length; i++) { // a bottle brush
    const a = o.tail[i - 1], b = o.tail[i], d = Math.hypot(b.x - a.x, b.y - a.y, b.z - a.z) || 1, w = { x: (b.x - a.x) / d, y: (b.y - a.y) / d, z: (b.z - a.z) / d };
    const s = i % 2 ? 1 : -1, out = Math.hypot(w.y, w.x) || 1; // sideways as the viewer sees it, and a little on along the tail
    spike(b, { x: -w.y / out * s + w.x * 0.5, y: w.x / out * s + w.y * 0.5, z: w.z * 0.5 }, 5.5);
  }
  return all;
};

let shown = C.sit.pose(0, 0), from = shown, name = "sit", blend = 1, yaw = -45 * DEG;
const out = new Float64Array(3); // head x, head y, op count
let ready, facing = 0; // the pose and direction `paint` draws

/// Moves on by dt and returns a name for the picture now due, or "" when it is a one-off.
/// heading: 0 faces the viewer, positive turns to the right.
function step(dt, pose, t, heading, speed, effort, sway) {
  clock += dt;
  const stride = pose === "run" ? 100 : pose === "walk" ? 40 : 60;
  gait = frac(gait + Math.min(speed / stride, pose === "run" ? 3.6 : 3) * dt);
  if (pose !== name) { from = shown; name = pose; blend = 0; }
  blend = Math.min(1, blend + dt / (/Paw/.test(pose) ? 0.07 : pose === "roll" ? 0.1 : 0.17));
  const ease = blend * blend * (3 - 2 * blend);
  if (pose in views) heading = (heading > 0 ? 1 : -1) * views[pose];
  yaw = wrap(yaw + wrap(heading - yaw) * (1 - Math.exp(-dt * 14)));
  const reach = holds[pose] ?? 10.5;
  arm += (reach - arm) * (1 - Math.exp(-dt * 18));
  if (Math.abs(reach - arm) < 0.05) arm = reach;
  const near = (v, to) => Math.abs(to - v) < 0.02 ? to : v + (to - v) * (1 - Math.exp(-dt * 16)), raised = fluff[pose] || 0;
  fur = near(fur, raised); arch = near(arch, pose === "shock" ? 1 : 0);

  const loop = loops[pose === "lie" && t > 0.9 ? "resting" : pose];
  const cell = loop && Math.min(loop.n - 1, Math.floor(loop.at(t) * loop.n));
  const flip = pose in views && heading > 0, made = loop ? loop.pose(cell / loop.n) : poses[pose](t, effort, flip ? -sway : sway), goal = flip ? mirror(made) : made;
  Faces.feel(pose, goal, loop && loop.t ? cell / loop.n * loop.t : t);
  shown = blend < 1 ? lerp(from, goal, ease) : goal;
  ready = shown; facing = yaw;
  if (!loop || blend < 1 || arm !== reach || fur !== raised || arch !== (pose === "shock" ? 1 : 0)) return "";
  const turn = Math.round(yaw / TAU * turns);
  facing = turn / turns * TAU;
  return `${pose}${flip ? " flipped" : ""} ${loop.n} ${cell} ${(turn + turns) % turns}`;
}

/// Records the drawing for the last step. gripX/gripY: where the paws must land, or NaN.
function paint(scale, originX, originY, gripX, gripY) {
  const ease = blend * blend * (3 - 2 * blend), p = merge(CatPose.make(), ready);
  p.root.yaw += facing;
  CatRig.DIM.upper = CatRig.DIM.fore = arm;

  const body = CatRig.solve(p), head = CatRig.project(body.head);
  let dx = 0, dy = 0;
  if (gripX === gripX) {
    // The paws, or the fold of its neck.
    const neck = name === "scruff" && fold(body, p.root.yaw, 1), a = CatRig.project(neck || body.legFL.foot), b = CatRig.project(neck || body.legFR.foot);
    dx = (gripX - (a.x + b.x) / 2) * ease; dy = (-gripY - (a.y + b.y) / 2) * ease;
  }
  ctx.n = 0; ctx.m = [scale, 0, 0, scale, originX, originY]; ctx.stack.length = 0; ctx.globalAlpha = 1;
  CatRig.draw(ctx, p, { x: dx, y: dy });
  out[0] = head.x + dx; out[1] = head.y + dy; out[2] = ctx.n;
}
