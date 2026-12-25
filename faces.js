// The faces the cat makes, on top of the eyes and mouth of black-cat.js.
"use strict";
const Faces = (() => {
  const PINK = "#F0788A", TEARS = "#9ED7F2";
  const clip = (v, a, b) => Math.min(Math.max(v, a), b), cos = Math.cos, sin = Math.sin, PI = Math.PI;

  /// What the face says in each pose, on top of what the pose itself does.
  /// open; pupil: the size of a small one, for a stare; slant: lid, + angry, - sad;
  /// kind: star, heart, blank, smile (^), squeeze (> <), weep; big: times its size; blush.
  const moods = {
    meerkat: { open: 1.1, pupil: 0.6 }, ponder: { open: 1, pupil: 0.8 }, run: { open: 0.85, slant: 0.15 }, lie: { open: 0.62 }, stretch: { kind: "smile" }, yawn: { kind: "squeeze" },
    stalk: { open: 1.2, pupil: 0.45 }, startled: { open: 1.25, pupil: 0.3 }, slip: { open: 1.25, kind: "blank" }, scruff: { open: 1.1, pupil: 0.6, big: 1.1 }, jump: { open: 1.15 },
    leftPaw: { open: 1.1 }, rightPaw: { open: 1.1 }, bothPaws: { open: 0.75, slant: 0.25 }, eat: { kind: "smile" },
    tug: { open: 0.6, slant: 0.3 }, hang: { open: 1.1, pupil: 0.5 }, perch: { open: 0.6, slant: 0.3 },
    annoyed: { open: 0.5, slant: 0.35 }, phew: { open: 0.35, kind: "blank" }, boxed: { open: 1.05 }, proud: { kind: "smile", blush: true }, purr: { kind: "smile", blush: true },
    joy: { kind: "squeeze", blush: true }, cry: { open: 1, kind: "weep", big: 1.15 }, starry: { open: 1.05, kind: "star", big: 1.6 }, love: { open: 1, kind: "heart", big: 1.6, blush: true },
    shock: { open: 1.25, pupil: 0.35, big: 1.25 }, speechless: { open: 0.38, kind: "blank" }, melt: { open: 0.42 }, fired: { open: 0.62, slant: 0.4, big: 1.15 },
    shy: { open: 1, pupil: 0.8, big: 1.1, blush: true }, sulk: { open: 0.5, slant: 0.25 }
  };
  let now = {};

  const line = (o, points, close) => { o.beginPath(); points.forEach((q, i) => i ? o.lineTo(q.u, q.v) : o.moveTo(q.u, q.v)); if (close) o.closePath(); };
  const shape = (o, points, fill, stroke, width) => {
    const p = points.filter(q => q.ok);
    if (p.length < 4) return;
    line(o, p, true);
    if (fill) { o.fillStyle = fill; o.fill(); }
    if (stroke) { o.strokeStyle = stroke; o.lineWidth = width; o.stroke(); }
  };
  const draw = (o, points, colour, width) => {
    const p = points.filter(q => q.ok);
    if (p.length > 1) { line(o, p); o.strokeStyle = colour; o.lineWidth = width; o.stroke(); }
  };
  const ring = (n, f) => Array.from({ length: n }, (_, i) => f(cos(i / n * PI * 2), sin(i / n * PI * 2)));
  const star = (r, f) => Array.from({ length: 16 }, (_, i) => { const k = i % 4 === 0 ? r : i % 2 ? r * 0.42 : r * 0.36; return f(sin(i / 8 * PI) * k, cos(i / 8 * PI) * k); });
  const heart = (r, f) => Array.from({ length: 24 }, (_, i) => { const a = i / 24 * PI * 2; return f(r * sin(a) ** 3, r * (0.85 * cos(a) - 0.33 * cos(2 * a) - 0.13 * cos(3 * a) - 0.06 * cos(4 * a))); });

  const cat = CatRig.ANIMALS.cat, amber = CatRig.COATS.black.eye, width = 1.6;
  const eye = (o, body, pose, kit, side) => {
    const e = pose.eyes, on = kit.decal(body, side * 0.485, 0.12, 1.2), rx = 6 * (now.big || 1), ry = 6.4 * (now.big || 1);
    if (on(0, 0).f < 0.03) return;
    o.lineCap = o.lineJoin = "round";
    const open = clip(e.open, 0, 1.25), blink = open < 0.12, dizzy = (e.dizzy || 0) > 0.5;
    const kind = dizzy ? "swirl" : blink ? "line" : now.kind || ((e.happy || 0) > 0.5 ? "smile" : null);
    const bar = f => Array.from({ length: 13 }, (_, i) => { const x = i / 6 - 1; return on(x * rx * 0.8, f(x)); });
    if (kind === "smile") return draw(o, bar(x => ry * (0.3 - 0.55 * x * x)), amber, width * 1.25);
    if (kind === "line") return draw(o, bar(x => ry * (-0.3 + 0.12 * x * x)), amber, width * 1.25);
    if (kind === "squeeze") return draw(o, [[0.7, 0.55], [-0.5, 0], [0.7, -0.55]].map(([x, y]) => on(side * x * rx, y * ry)), amber, width * 1.25);

    if (kind === "weep") { // shut tight, with a stream from each
      const flow = Array.from({ length: 9 }, (_, i) => on(rx * (0.15 + 0.1 * sin(i * 1.3 - now.t * 0.9 * PI * 4)), -ry * (0.1 + 0.32 * i)));
      draw(o, flow, TEARS, 5.2); draw(o, flow.filter((_, i) => (i + Math.floor(now.t * 0.9 * 8 + 0.01)) % 4 < 2), "#E4F6FF", 1.6);
      return draw(o, bar(x => ry * (-0.25 + 0.5 * x * x + 0.25 * x * side)), amber, width * 1.35);
    }

    // A drooping lid cuts the eye off in a straight line.
    const drop = kind === "swirl" || open > 0.96 && !now.slant ? 99 : ry * (-0.75 + 1.7 * Math.min(open, 1));
    const lid = x => drop + (now.slant || 0) * x * side, grow = open > 1 ? 1 + (open - 1) * 0.3 : 1;
    const at = (x, y) => on(x, Math.min(y, lid(x)));
    if (kind === "swirl") {
      draw(o, Array.from({ length: 35 }, (_, i) => { const a = i / 34 * PI * 4.4 + (e.phase || 0) * side, r = 0.8 * i / 34; return on(cos(a) * rx * r, sin(a) * ry * r); }), amber, width * 0.9);
    } else if (kind === "star") shape(o, star(rx * 0.85, on), amber);
    else if (kind === "heart") shape(o, heart(rx * 0.72, on), PINK);
    else if (kind !== "blank" && now.pupil) {
      const cx = -side * rx * 0.1 + clip(e.lookX || 0, -1, 1) * rx * (1 - 0.4 * now.pupil) * 0.8, cy = clip(e.lookY || 0, -1, 1) * ry * (1 - 0.4 * now.pupil) * 0.85;
      shape(o, ring(26, (c, d) => at(cx + c * rx * 0.4 * now.pupil, cy + d * ry * 0.4 * now.pupil)), amber);
    }
    if (kind !== "star" && kind !== "heart") shape(o, ring(36, (c, d) => at(c * rx * grow, d * ry * grow)), null, amber, width);
  };
  const blush = (o, body, kit) => {
    if (!now.blush) return;
    const was = o.globalAlpha; o.globalAlpha = was * 0.7;
    for (const s of [1, -1]) { const on = kit.decal(body, s * 0.78, -0.2, 1); if (on(0, 0).f > 0.1) shape(o, ring(14, (c, d) => on(c * 3.6, d * 1.9)), PINK); }
    o.globalAlpha = was;
  };
  // The author's own eyes stay, except for what they cannot say.
  cat.face = (o, body, pose, kit) => {
    if (!cat.eyes) for (const side of body.headAxes.z.x > 0 ? [1, -1] : [-1, 1]) eye(o, body, pose, kit, side); // the far one first
    blush(o, body, kit);
  };
  const ownWords = m => !!(m.slant || m.kind && m.kind !== "smile" || m.pupil);

  return {
    /// Sets the face for the pose of this name, `t` seconds in.
    feel(name, pose, t) {
      now = { ...moods[name], t };
      if (now.open && pose.eyes.open > 0.35) pose.eyes.open = now.open; // but let it blink
      cat.eyes = !ownWords(now) || (pose.eyes.dizzy || 0) > 0.5;
      if (now.kind === "smile" && cat.eyes) pose.eyes.happy = 1;
    }
  };
})();
