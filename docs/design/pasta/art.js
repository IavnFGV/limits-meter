/* Рисунок сцены. О лимитах и порядке кадров ничего не знает: получает готовое описание кадра.
   Единицы: фильм 312 x 270 (начало в левом верхнем углу правой половины), стол 168 x 270. */
(root => {
const TAU = Math.PI * 2, FW = 312, FH = 270, HEAD = { x: 154, y: 104 }, Q = 4;
let c;
const H = n => { const x = Math.sin(n * 91.7 + 13.3) * 43758.5453; return x - Math.floor(x); };
const clamp = (v, a = 0, b = 1) => Math.max(a, Math.min(b, v)), lerp = (a, b, k) => a + (b - a) * k;
const ease = k => { k = clamp(k); return k * k * (3 - 2 * k); }, span = (u, a, b) => ease((u - a) / (b - a));
const with_ = (ctx, f) => { const old = c; c = ctx; try { f(); } finally { c = old; } };
const push = f => { c.save(); f(); c.restore(); };
const at = (x, y, a, f) => push(() => { c.translate(x, y); if (a) c.rotate(a); f(); });
const fill = s => { c.fillStyle = s; c.fill(); };
const stroke = (s, w = 1) => { c.strokeStyle = s; c.lineWidth = w; c.stroke(); };
const lin = (x0, y0, x1, y1, ...s) => { const g = c.createLinearGradient(x0, y0, x1, y1); s.forEach((v, i) => g.addColorStop(i / (s.length - 1), v)); return g; };
const rad = (x, y, r, ...s) => { const g = c.createRadialGradient(x, y, 0, x, y, r); s.forEach((v, i) => g.addColorStop(i / (s.length - 1), v)); return g; };
const oval = (x, y, rx, ry = rx, a = 0) => { c.beginPath(); c.ellipse(x, y, Math.max(.01, rx), Math.max(.01, ry), a, 0, TAU); };
const box = (x, y, w, h, r = 0) => { c.beginPath(); c.roundRect(x, y, w, h, r); };
const path = d => new Path2D(d);
const poly = (p, close = true) => { c.beginPath(); p.forEach(([x, y], i) => i ? c.lineTo(x, y) : c.moveTo(x, y)); if (close) c.closePath(); };
const cache = new Map();
/** Картинка рисуется один раз, дальше только ставится на место. */
function sprite(key, x, y, w, h, draw) {
  let s = cache.get(key);
  if (!s) {
    const el = document.createElement('canvas'); el.width = Math.ceil(w * Q); el.height = Math.ceil(h * Q);
    const ctx = el.getContext('2d'); ctx.scale(Q, Q); ctx.translate(-x, -y);
    with_(ctx, () => draw(ctx)); cache.set(key, s = el);
  }
  c.drawImage(s, x, y, w, h);
}

// ---------------------------------------------------------------- еда
const strandColors = { wet: ['#7d3410', '#e39a35', '#ffd98a'], plain: ['#8a5a14', '#eebc4c', '#fff0b8'], dry: ['#7c6a3c', '#d2bd80', '#f3e7bd'] };
function strand(draw, kind = 'plain', w = 2.6) {
  const [dark, mid, light] = strandColors[kind]; c.lineCap = 'round'; c.lineJoin = 'round';
  c.beginPath(); draw(); stroke(dark, w + 1.1); stroke(mid, w);
  push(() => { c.translate(-w * .16, -w * .2); c.globalAlpha *= .75; stroke(light, w * .28); });
}
/** Гнездо спагетти: клубок завитков с тенью внизу. */
function nest(x, y, rx, ry, kind, n, seed = 0) {
  oval(x, y + ry * .15, rx * .95, ry * .9); fill(kind === 'dry' ? '#8d7a48' : '#a3661d');
  for (let i = 0; i < n; i++) {
    const k = i / n, a = H(i + seed) * TAU, d = Math.sqrt(H(i + seed + 50)) * (1 - k * .35), px = x + Math.cos(a) * rx * .62 * d, py = y + Math.sin(a) * ry * .62 * d - k * ry * .28;
    const r = rx * (.24 + H(i + 9 + seed) * .24), s = H(i + 21 + seed) * TAU;
    strand(() => c.ellipse(px, py, r, r * ry / rx * 1.15, H(i + 33) * .8 - .4, s, s + 2.6 + H(i + 5) * 2.4), kind, clamp(rx / 13, 1.4, 2.6));
  }
}
function sauceBlob(x, y, rx, ry, seed = 0) {
  c.beginPath();
  for (let i = 0; i <= 24; i++) { const a = i / 24 * TAU, k = 1 + .1 * Math.sin(a * 3 + seed) + .07 * Math.sin(a * 5 + seed * 2); c.lineTo(x + Math.cos(a) * rx * k, y + Math.sin(a) * ry * k); }
  c.closePath(); fill(lin(x, y - ry, x, y + ry, '#e2432a', '#b3200f', '#7d1208'));
  push(() => { c.globalAlpha *= .55; oval(x - rx * .35, y - ry * .42, rx * .3, ry * .13, -.2); fill('#ffb9a2'); });
}
function drop(x, y, r) { c.beginPath(); c.moveTo(x, y - r * 2); c.bezierCurveTo(x + r * .4, y - r, x + r, y - r * .5, x + r, y); c.arc(x, y, r, 0, Math.PI); c.bezierCurveTo(x - r, y - r * .5, x - r * .4, y - r, x, y - r * 2); fill('#c22a16'); oval(x - r * .3, y - r * .1, r * .22, r * .3); fill('#ff9d86'); }

// ---------------------------------------------------------------- маска
const FACE = { // лицо на маске: где глаза и рот, цвет войлока вокруг рта
  claude: { eyes: [[-17, -12, 12.5], [15, -14, 10.5]], mouth: [1, 17], lip: '#7d3016', lid: '#c4633f', top: -47 },
  codex:  { eyes: [[-19, -13, 12.5], [18, -11, 10.5]], mouth: [0, 17], lip: '#2f8a80', lid: '#39454b', top: -54 },
  ag:     { eyes: [[-16, -12, 12], [15, -14, 10]],     mouth: [0, 16], lip: '#24376e', lid: '#5a76c4', top: -48 },
  cat:     { eyes: [[-18, -10, 12], [17, -12, 10.5]],  mouth: [0, 20], lip: '#4a4f57', lid: '#7d848e', top: -44 },
  frog:    { eyes: [[-25, -42, 14], [24, -44, 12]],    mouth: [0, 12], lip: '#2c6424', lid: '#5fa845', top: -50 },
  panda:   { eyes: [[-19, -9, 10.5], [18, -11, 9.5]],  mouth: [0, 21], lip: '#55524c', lid: '#1d1d20', top: -46 },
  pig:     { eyes: [[-20, -17, 10.5], [19, -19, 9.5]], mouth: [0, 27], lip: '#b0566a', lid: '#e08a9b', top: -46 },
  chicken: { eyes: [[-18, -14, 12.5], [17, -16, 11]],  mouth: [0, 15], lip: '#e8952b', lid: '#d9d2c2', top: -48 },
  alien:   { eyes: [[-21, -14, 16], [20, -16, 14.5]],  mouth: [0, 25], lip: '#3c7a4c', lid: '#6cc27f', top: -58 },
  robot:   { eyes: [[-18, -14, 13], [18, -14, 11]],    mouth: [0, 18], lip: '#3d474d', lid: '#7b8a92', top: -46 },
  skull:   { eyes: [[-18, -10, 9.5], [17, -12, 8.5]],  mouth: [0, 27], lip: '#8a7c62', lid: '#2a241c', top: -50 },
  pumpkin: { eyes: [[-20, -11, 12], [18, -13, 10.5]],  mouth: [0, 19], lip: '#8a3a08', lid: '#d9741c', top: -42 },
  cactus:  { eyes: [[-14, -14, 11.5], [14, -16, 10]],  mouth: [0, 16], lip: '#1f5a34', lid: '#4c9a5c', top: -58 },
  octopus: { eyes: [[-18, -8, 13], [17, -10, 11.5]],   mouth: [0, 19], lip: '#6d2a6b', lid: '#a854a0', top: -60 },
  granny:  { eyes: [[-17, -8, 11], [16, -9, 9.5]],     mouth: [0, 20], lip: '#b2344a', lid: '#d9a583', top: -50 },
};
function plush(r, seed, n, light, dark) { // ворс
  for (let i = 0; i < n; i++) { const a = H(i + seed) * TAU, d = Math.sqrt(H(i * 1.7 + seed)) * r, x = Math.cos(a) * d, y = Math.sin(a) * d, l = 1.5 + H(i + 3) * 2.2, b = a + (H(i + 4) - .5) * 1.2;
    c.beginPath(); c.moveTo(x, y); c.lineTo(x + Math.cos(b) * l, y + Math.sin(b) * l); stroke(H(i + 7) > .5 ? light : dark, .45); }
}
/** Прядь меха от центра наружу. */
function tuft(a, r0, r1, w, bend, tones) {
  const cs = Math.cos(a), sn = Math.sin(a), tip = [Math.cos(a + bend) * r1, Math.sin(a + bend) * r1], m = (r0 + r1) / 2, nx = -sn * w, ny = cs * w;
  c.beginPath(); c.moveTo(cs * r0 + nx, sn * r0 + ny); c.quadraticCurveTo(cs * m + nx * 1.1, sn * m + ny * 1.1, ...tip); c.quadraticCurveTo(cs * m - nx * .9, sn * m - ny * .9, cs * r0 - nx, sn * r0 - ny); c.closePath();
  fill(lin(cs * r0, sn * r0, ...tip, ...tones)); stroke('rgba(60,18,5,.25)', .5);
  c.beginPath(); c.moveTo(cs * r0, sn * r0); c.quadraticCurveTo(cs * m + nx * .3, sn * m + ny * .3, lerp(cs * m, tip[0], .8), lerp(sn * m, tip[1], .8)); stroke('rgba(255,225,200,.22)', .7);
}
/** Черновые герои: простые формы, один объёмный шар и пара примет. Дорисовать, когда выберем лучших. */
const pair = f => { for (const q of [-1, 1]) f(q); };
function ball(x, y, rx, ry, tones, n = 700) { oval(x + 3, y + 5, rx, ry); fill('rgba(0,0,0,.45)'); oval(x, y, rx, ry); fill(rad(x - rx * .32, y - ry * .4, Math.max(rx, ry) * 1.55, ...tones)); if (n) push(() => { oval(x, y, rx, ry); c.clip(); c.translate(x, y); plush(Math.max(rx, ry), 6, n, 'rgba(255,255,255,.2)', 'rgba(0,0,0,.16)'); }); }
function line(points, ink, w) { c.lineCap = c.lineJoin = 'round'; c.beginPath(); points.forEach(p => c.lineTo(...p)); stroke(ink, w); }
const DRAFT = {
  cat() {
    pair(q => { poly([[q * 14, -38], [q * 44, -76], [q * 50, -18]]); fill(lin(0, -76, 0, -18, '#a4abb5', '#5b626c')); poly([[q * 24, -40], [q * 41, -63], [q * 43, -28]]); fill('#e3a0a6'); });
    ball(0, 0, 52, 46, ['#c9ced6', '#8b929d', '#434952']); for (const x of [-12, 0, 12]) line([[x, -43], [x * .7, -30]], '#4b515b', 4.5);
    ball(-11, 17, 16, 12, ['#ffffff', '#e7e6e2', '#b5b2ab'], 0); ball(11, 17, 16, 12, ['#ffffff', '#e7e6e2', '#b5b2ab'], 0); poly([[-6, 1], [6, 1], [0, 8]]); fill('#d9707c');
    pair(q => { for (const y of [6, 14, 22]) line([[q * 26, y], [q * 68, y * 1.7 - 14]], 'rgba(255,255,255,.75)', 1); });
  },
  frog() { pair(q => ball(q * 25, -42, 20, 19, ['#a8dd80', '#5fa845', '#2c6424'], 200)); ball(0, 4, 62, 42, ['#b4e68c', '#62ad47', '#25591e']); ball(0, 24, 44, 19, ['#eef7c8', '#cfe39a', '#8fae5c'], 0); pair(q => { oval(q * 7, -9, 2, 1.5); fill('#1e4a18'); oval(q * 46, 2, 7, 4.5); fill('rgba(240,130,120,.45)'); }); for (let i = 0; i < 9; i++) { oval(-38 + H(i) * 76, -26 + H(i + 5) * 14, 2 + H(i + 9) * 2.5); fill('rgba(35,95,28,.45)'); } },
  panda() { pair(q => ball(q * 40, -38, 17, 17, ['#55565c', '#242428', '#0c0c0e'], 200)); ball(0, 0, 54, 48, ['#ffffff', '#ece9e2', '#a5a199']); pair(q => { oval(q * 20, -7, 17, 20, q * .5); fill('#242428'); }); ball(0, 19, 25, 17, ['#ffffff', '#f3f0ea', '#c9c5bc'], 0); oval(0, 6, 7, 4.5); fill('#1c1c1f'); },
  pig() { pair(q => { poly([[q * 18, -38], [q * 52, -62], [q * 48, -16]]); fill(lin(0, -60, 0, -16, '#e98fa2', '#b85a70')); }); ball(0, 0, 54, 47, ['#ffd3d9', '#ef9fae', '#a85568']); ball(0, 4, 19, 13, ['#ffc0ca', '#e2869a', '#a34d62'], 0); pair(q => { oval(q * 7, 4, 3.4, 5); fill('#6e2a3b'); oval(q * 38, 12, 9, 6); fill('rgba(230,80,110,.35)'); }); },
  chicken() { for (const [x, y, k] of [[-14, -50, 11], [2, -57, 13], [17, -49, 10]]) ball(x, y, k, k * 1.2, ['#ff7a68', '#d63325', '#7d130c'], 0); pair(q => ball(q * 9, 41, 9, 14, ['#ff7a68', '#d63325', '#7d130c'], 0)); ball(0, 0, 49, 48, ['#ffffff', '#f3eee2', '#b3aa97']); poly([[-27, 14], [0, -7], [27, 14], [0, 38]]); fill(lin(0, -7, 0, 38, '#ffd05a', '#e8952b', '#a65a0e')); },
  alien() { pair(q => { line([[q * 14, -50], [q * 26, -76]], '#3c7a4c', 4); ball(q * 27, -79, 7, 7, ['#fff6a8', '#e8c93a', '#8f7410'], 0); }); c.beginPath(); c.moveTo(0, 54); c.bezierCurveTo(-34, 46, -62, 2, -52, -28); c.bezierCurveTo(-42, -66, 42, -66, 52, -28); c.bezierCurveTo(62, 2, 34, 46, 0, 54); c.closePath(); fill(rad(-16, -30, 96, '#c2f5c4', '#6cc27f', '#23593a')); push(() => { c.clip(); plush(66, 4, 700, 'rgba(255,255,255,.2)', 'rgba(0,40,10,.18)'); }); oval(0, -40, 9, 7); fill('#b9a3ea'); oval(0, -40, 4, 4); fill('#1b1033'); pair(q => { oval(q * 4, 8, 1.4, 2.4); fill('#245a38'); }); },
  robot() { line([[-54, -30], [-46, -66], [46, -66], [54, -30]], '#59656c', 4); c.beginPath(); c.moveTo(-54, -42); c.lineTo(54, -42); c.lineTo(43, 50); c.quadraticCurveTo(0, 58, -43, 50); c.closePath(); fill(lin(-54, 0, 54, 0, '#7f8d95', '#e6edf0', '#a5b2b9', '#59656c')); stroke('#3b454a', 1.5); box(-58, -47, 116, 10, 4); fill(lin(0, -47, 0, -37, '#f2f6f8', '#7c8a92')); for (const y of [-30, 42]) for (let i = 0; i < 6; i++) { oval(-38 + i * 15, y, 2); fill('#5e6b72'); } box(-34, -28, 68, 28, 8); fill('#263036'); pair(q => { ball(q * 52, 2, 7, 11, ['#ff9d7c', '#d4512e', '#74240f'], 0); }); for (let i = 0; i < 5; i++) { oval(-28 + H(i) * 60, 30 + H(i + 4) * 14, 3 + H(i + 2) * 4, 2 + H(i + 3) * 2); fill('rgba(160,80,30,.3)'); } },
  skull() { box(-28, 14, 56, 40, 13); fill(lin(0, 14, 0, 54, '#efe6d0', '#a99b7c')); ball(0, -8, 52, 44, ['#fffbee', '#e9dfc6', '#94866a'], 350); pair(q => { oval(q * 18, -10, 15, 16); fill(rad(q * 18, -8, 16, '#0c0906', '#2a241c', '#51472f')); }); poly([[-5, 12], [0, 2], [5, 12]]); fill('#2a241c'); line([[20, -50], [14, -40], [22, -35], [17, -28]], 'rgba(80,65,40,.7)', 1.4); },
  pumpkin() { box(-6, -66, 13, 26, 4); fill(lin(-6, 0, 7, 0, '#8fa04a', '#4c5a1e')); for (const [x, k] of [[-36, 24], [36, 24], [-20, 27], [20, 27], [0, 27]]) ball(x, 2, k, 45, ['#ffb75a', '#e87f1e', '#97420a'], 0); pair(q => { c.beginPath(); c.ellipse(q * 13, 2, 9, 42, 0, 0, TAU); stroke('rgba(120,50,5,.3)', 1.6); }); },
  cactus() { pair(q => { line([[q * 36, 14], [q * 60, 10], [q * 61, -18 - q * 8]], '#225f38', 19); line([[q * 36, 13], [q * 59, 9], [q * 60, -18 - q * 8]], '#4c9a5c', 14); }); c.beginPath(); c.roundRect(-41, -58, 82, 114, 40); fill(rad(-14, -34, 96, '#a9e0a0', '#4c9a5c', '#1b4a2b')); for (const x of [-26, -9, 9, 26]) line([[x, -48 + Math.abs(x) * .5], [x, 50]], 'rgba(20,70,40,.35)', 1.6); for (let i = 0; i < 46; i++) { const x = -36 + H(i) * 72, y = -46 + H(i + 50) * 94; line([[x, y], [x + (H(i + 7) - .5) * 7, y - 5]], 'rgba(250,250,220,.85)', .9); } for (let i = 0; i < 6; i++) { const a = i / 6 * TAU; oval(14 + Math.cos(a) * 7, -60 + Math.sin(a) * 6, 5); fill('#f07ab0'); } oval(14, -60, 4); fill('#ffd84f'); },
  octopus() { for (let i = 0; i < 6; i++) { const x = -40 + i * 16, s = i < 3 ? -1 : 1; c.lineCap = 'round'; c.beginPath(); c.moveTo(x, 30); c.bezierCurveTo(x + s * 4, 52, x + s * 20, 56, x + s * 17, 40); stroke('#6d2a6b', 13); stroke('#b45fae', 9); } ball(0, -10, 52, 54, ['#f0b3e6', '#b45fae', '#592056']); for (let i = 0; i < 7; i++) { oval(-30 + H(i + 3) * 62, -52 + H(i + 12) * 22, 2.5 + H(i) * 3.5); fill('rgba(255,215,250,.35)'); } },
  granny() { ball(0, -54, 20, 18, ['#ffffff', '#d3d3da', '#85858f'], 200); ball(0, -8, 55, 50, ['#fbfbfd', '#cfcfd7', '#7e7e89']); ball(0, 4, 43, 44, ['#ffe2cc', '#ecbb9a', '#a86c4c'], 0); pair(q => { ball(q * 24, -33, 21, 11, ['#ffffff', '#dadae1', '#94949e'], 120); oval(q * 27, 14, 9, 6); fill('rgba(230,95,95,.35)'); oval(q * 17, -8, 16, 14.5); stroke('#7a4a9a', 2.6); oval(q * 45, 20, 4); fill('#f3e3b0'); line([[q * 34, 2], [q * 39, -1]], 'rgba(140,80,50,.5)', 1); }); line([[-2, -9], [2, -9]], '#7a4a9a', 2.6); oval(0, 6, 5, 4); fill('rgba(190,110,80,.6)'); },
};
/** Маски придуманы для этой сцены. Знаков сервисов на них нет и быть не должно. */
function headBase(svc) {
  sprite('head-' + svc, -100, -100, 200, 200, () => {
    if (svc === 'claude') { // рыжий лохматик с круглыми ушами
      for (const [n, r1, w, tones, seed] of [[46, 74, 8, ['#6b2a12', '#7d3417', '#4f1c0a'], 1], [44, 67, 7, ['#a14a28', '#b75a34', '#7f3517'], 80], [40, 59, 6, ['#c4663f', '#dd8157', '#b05530'], 160]])
        for (let i = 0; i < n; i++) tuft(i / n * TAU + H(i + seed) * .16, 30, r1 * (.84 + H(i + seed + 9) * .3), w, (H(i + seed + 20) - .5) * .5, tones);
      for (const q of [-1, 1]) { oval(q * 38, -39, 15, 15); fill(rad(q * 38 - 4, -44, 24, '#e58d64', '#b9562f', '#6f2a11')); oval(q * 38, -37, 8, 8.5); fill(rad(q * 38, -36, 10, '#f4c3a8', '#c07a5b')); }
      push(() => { c.filter = `blur(${3 * Q}px)`; oval(3, 5, 42, 41); fill('rgba(60,18,5,.55)'); });
      oval(0, 0, 42, 41); fill(rad(-14, -17, 68, '#f3a883', '#d67e55', '#8a4023'));
      plush(41, 1, 1100, 'rgba(255,215,190,.34)', 'rgba(95,30,10,.28)');
      for (let i = 0; i < 9; i++) tuft(-Math.PI / 2 + (i - 4) * .13, 32, 50 + H(i) * 12, 4.5, (i - 4) * .09, ['#dd8157', '#e9986f', '#c4663f']);
    } else if (svc === 'codex') { // плюшевый монитор: светлый корпус, тёмный экран
      for (const q of [-1, 1]) { c.lineCap = 'round'; c.beginPath(); c.moveTo(q * 16, -50); c.quadraticCurveTo(q * 20, -66, q * 32, -72); stroke('#1c2427', 5); stroke('#6b777c', 3); oval(q * 33, -74, 7); fill(rad(q * 33 - 2, -77, 11, '#9ff0e6', '#45bcaf', '#1c6a62')); }
      box(-57, -49, 124, 110, 27); fill('#6f797e'); // бок корпуса
      box(-63, -54, 124, 110, 27); fill(lin(-60, -54, 60, 56, '#ffffff', '#e4e8ea', '#a9b2b7')); push(() => { box(-63, -54, 124, 110, 27); c.clip(); c.translate(-1, 1); for (let i = 0; i < 5; i++) { c.save(); c.translate(-48 + i * 24, -25 + (i % 2) * 52); plush(44, 10 + i, 420, 'rgba(255,255,255,.7)', 'rgba(70,85,95,.16)'); c.restore(); } });
      box(-51, -42, 100, 82, 19); fill('#0c1214'); box(-49, -40, 96, 78, 17); fill(rad(-16, -20, 88, '#4b5a61', '#253035', '#11181b')); push(() => { box(-49, -40, 96, 78, 17); c.clip(); plush(62, 5, 1300, 'rgba(180,225,225,.13)', 'rgba(0,0,0,.35)'); c.beginPath(); c.moveTo(-49, -10); c.lineTo(-18, -40); c.lineTo(-2, -40); c.lineTo(-49, 8); c.closePath(); fill('rgba(255,255,255,.06)'); });
      ['#e8553b', '#edbc52', '#45bcaf'].forEach((q, i) => { oval(30 + i * 9, 47.5, 3); fill(rad(29 + i * 9, 46.5, 4.5, '#fff', q)); });
    } else if (DRAFT[svc]) DRAFT[svc]();
    else { // летучая мышь: ей висеть вниз головой положено
      for (const q of [-1, 1]) { c.beginPath(); c.moveTo(q * 12, -36); c.quadraticCurveTo(q * 26, -88, q * 50, -80); c.quadraticCurveTo(q * 58, -44, q * 42, -20); c.closePath(); fill(lin(q * 10, -80, q * 50, -20, '#7f9be8', '#4562b4', '#22366f')); stroke('#182750', .8); c.beginPath(); c.moveTo(q * 23, -40); c.quadraticCurveTo(q * 32, -72, q * 45, -70); c.quadraticCurveTo(q * 49, -46, q * 39, -30); c.closePath(); fill('#e7a5b4'); }
      oval(4, 6, 50, 47); fill('#182750'); oval(0, 0, 50, 47); fill(rad(-16, -20, 78, '#9ab3f5', '#5876cc', '#24387a')); plush(48, 6, 1400, 'rgba(215,228,255,.32)', 'rgba(15,25,70,.28)');
    }
  });
}
function eye(x, y, r, look, lid, lidColor) {
  oval(x + 1, y + 1.6, r + 1, r + 1); fill('rgba(0,0,0,.35)');
  oval(x, y, r); fill(rad(x - r * .3, y - r * .4, r * 1.6, '#ffffff', '#f1eee6', '#a9a294'));
  const px = x + look[0] * r * .42, py = y + look[1] * r * .42;
  oval(px, py, r * .52); fill(rad(px, py + r * .15, r * .52, '#7a4a22', '#3a2110', '#140a04')); oval(px, py, r * .27); fill('#050302');
  oval(px - r * .2, py - r * .24, r * .15); fill('#fff'); oval(px + r * .2, py + r * .2, r * .07); fill('rgba(255,255,255,.7)');
  if (lid > .01) push(() => { oval(x, y, r + .5); c.clip(); c.beginPath(); const yy = y - r + 2 * r * lid; c.moveTo(x - r - 2, y - r - 3); c.lineTo(x - r - 2, yy - 1.5); c.quadraticCurveTo(x, yy + 3.5, x + r + 2, yy - 1.5); c.lineTo(x + r + 2, y - r - 3); c.closePath(); fill(lidColor); stroke('rgba(0,0,0,.45)', 1); });
  oval(x, y, r); stroke('rgba(30,15,8,.55)', .8);
}
function mouth(x, y, open, lip, mess, chew = 0) {
  const rx = 15 + open * 3 + chew * 2, ry = 2.6 + open * 12;
  if (mess > 0) for (let i = 0; i < 16 * mess; i++) { const a = H(i + 60) * TAU, d = 1 + H(i + 61) * .5; oval(x + Math.cos(a) * rx * d * 1.12, y + 2 + Math.sin(a) * (ry + 5) * d, 1 + H(i + 62) * 2.6, .8 + H(i + 63) * 2, a); fill(i % 3 ? 'rgba(178,34,16,.85)' : 'rgba(214,66,38,.9)'); }
  oval(x, y, rx + 3, ry + 3); fill(lip);
  push(() => { oval(x, y, rx, ry); c.clip(); c.fillStyle = rad(x, y + 3, 20, '#1b0303', '#3d0a08', '#250504'); c.fillRect(x - 25, y - 25, 50, 50);
    oval(x, y + ry * .95, rx * .66, ry * .6); fill(lin(x, y, x, y + ry, '#e2766c', '#9c3730'));
    c.fillStyle = lin(x, y - ry, x, y - ry + 6, '#c9c0a8', '#fffbee'); const n = 6, w = rx * 1.7 / n; // зубы разной ширины
    for (let i = 0; i < n; i++) { c.beginPath(); c.roundRect(x - rx * .85 + i * w + .4, y - ry - 2, w - .8, 5 + Math.min(4, open * 5) + H(i + 5) * 1.6, 1.4); c.fill(); }
  });
  push(() => { c.beginPath(); c.ellipse(x, y, rx + 2.2, ry + 2.2, 0, Math.PI * 1.1, Math.PI * 1.7); stroke('rgba(255,255,255,.28)', 1.1); });
}
function mask(svc, o) {
  const f = FACE[svc];
  headBase(svc);
  let e = f.eyes, at = [f.mouth[0], f.mouth[1]], size = 1; const lid = o.lid ?? .12;
  if (o.swap) e = [[e[0][0], e[0][1] + 5, 8], [e[1][0], e[1][1] - 2, 15]];
  if (o.jump) { at = [e[1][0] - 1, e[1][1] + 1]; size = .8; e = [e[0], [f.mouth[0], f.mouth[1] - 1, 14.5]]; } // рот на месте глаза, глаз на месте рта
  e.forEach(([x, y, r], i) => eye(x, y, r, o.look ?? [0, .3], o.jump && i ? o.poked ?? lid : lid, f.lid));
  push(() => { c.translate(...at); c.scale(size, size); mouth(0, 0, o.open ?? 0, f.lip, o.mess ?? 0, o.chew ?? 0); });
}

// ---------------------------------------------------------------- тело
const LOOK = {
  none:      { cloth: ['#8fa9b8', '#5d7787', '#33454f'], cuff: null },
  santa:     { cloth: ['#e2463a', '#b01d1d', '#620c12'], cuff: '#f7f4ee', full: true },
  halloween: { cloth: ['#4d4358', '#2a2333', '#120e18'], cuff: '#e07a1f', full: true },
  chef:      { cloth: ['#ffffff', '#dfe1e3', '#9da3a8'], cuff: '#c9ced2', full: true },
  space:     { cloth: ['#fafafa', '#cfd4d8', '#848c93'], cuff: '#e8702a', full: true, glove: true },
  birthday:  { cloth: ['#f0c65a', '#cc9730', '#7a5514'], cuff: null },
};
const SKIN = ['#f0c4a2', '#d39d78', '#8f5d42'];
/** Сужающийся рукав или предплечье с объёмом поперёк. */
function limb(a, b, r1, r2, tones) {
  const d = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1, nx = -(b[1] - a[1]) / d, ny = (b[0] - a[0]) / d, s = nx * -.6 + ny * -.8 > 0 ? 1 : -1;
  const t = Math.atan2(ny, nx);
  c.beginPath(); c.moveTo(a[0] + nx * r1, a[1] + ny * r1); c.lineTo(b[0] + nx * r2, b[1] + ny * r2); c.arc(b[0], b[1], r2, t, t - Math.PI, true); c.lineTo(a[0] - nx * r1, a[1] - ny * r1); c.arc(a[0], a[1], r1, t - Math.PI, t - TAU, true); c.closePath();
  const m = r1 * s; fill(lin(a[0] + nx * m, a[1] + ny * m, a[0] - nx * m, a[1] - ny * m, tones[0], tones[1], tones[1], tones[2])); stroke('rgba(20,12,8,.45)', .7);
}
function folds(a, b, r, n = 3) { const d = Math.hypot(b[0] - a[0], b[1] - a[1]) || 1, ux = (b[0] - a[0]) / d, uy = (b[1] - a[1]) / d;
  for (let i = 0; i < n; i++) { const k = .55 + i * .16, x = lerp(a[0], b[0], k), y = lerp(a[1], b[1], k), w = r * (.8 - i * .1); c.beginPath(); c.moveTo(x - uy * w, y + ux * w); c.quadraticCurveTo(x + ux * 4, y + uy * 4, x + uy * w * .3, y - ux * w * .3); stroke('rgba(0,0,0,.24)', 1.1); } }
function elbowOf(s, h, l1, l2, bend) {
  const dx = h[0] - s[0], dy = h[1] - s[1], d = clamp(Math.hypot(dx, dy), Math.abs(l1 - l2) + 1, l1 + l2 - 1), a = Math.atan2(dy, dx), k = Math.acos(clamp((l1 * l1 + d * d - l2 * l2) / (2 * l1 * d), -1, 1));
  return [s[0] + Math.cos(a + k * bend) * l1, s[1] + Math.sin(a + k * bend) * l1];
}
function arm(s, h, bend, wear, l1 = 50, l2 = 50) {
  const k = LOOK[wear], e = elbowOf(s, h, l1, l2, bend), d = Math.hypot(h[0] - e[0], h[1] - e[1]) || 1, u = [(h[0] - e[0]) / d, (h[1] - e[1]) / d];
  const wrist = [h[0] - u[0] * 7, h[1] - u[1] * 7], cuff = k.full ? [h[0] - u[0] * 15, h[1] - u[1] * 15] : [lerp(e[0], h[0], .3), lerp(e[1], h[1], .3)];
  limb(cuff, wrist, k.full ? 6 : 8, 5.2, k.glove ? k.cloth : SKIN);
  limb(s, e, 15, 11.5, k.cloth); folds(s, e, 11);
  limb(e, cuff, 11.5, k.full ? 8.5 : 10, k.cloth); if (k.full) folds(e, cuff, 8, 2);
  const c2 = [cuff[0] - u[0] * 4, cuff[1] - u[1] * 4], w = k.full ? 10 : 11; // манжета или закатанный рукав
  limb(c2, cuff, w, w, k.cuff ? [k.cuff, k.cuff, '#6b6560'] : k.cloth);
  return { u, e };
}
/** Кулак на рукояти. Рукоять идёт по оси y; side: с какой стороны запястье. */
function fist(side, front, glove, extra) {
  const t = glove ? ['#ffffff', '#cfd4d8', '#838b92'] : SKIN;
  if (!front) { box(side > 0 ? -2 : -10, -10, 12, 21, 5.5); fill(lin(-8, -8, 8, 10, t[1], t[2])); stroke('rgba(50,22,10,.6)', .7); return; }
  const n = extra ? 5 : 4;
  for (let i = 0; i < n; i++) { const y = -10 + i * (21 / n), l = [12, 13.5, 13, 10.5, 9][i];
    push(() => { c.scale(side, 1); box(-6.5, y, l, 21 / n + .5, 2.6); fill(lin(-6, y, -4, y + 5.4, t[0], t[1], t[2])); stroke('rgba(60,25,12,.65)', .6); if (!glove) { box(-6, y + 1.2, 2.4, 2.4, 1); fill('rgba(255,232,214,.75)'); } }); }
  push(() => { c.scale(side, 1); c.translate(3.5, -8); c.rotate(-.95); box(-3, -9, 6, 13, 3); fill(lin(-3, 0, 3, 0, t[0], t[1], t[2])); stroke('rgba(60,25,12,.6)', .6); });
}
function openHand(side, glove, extra) { // ладонь вверх, пальцы веером
  const t = glove ? ['#ffffff', '#cfd4d8', '#838b92'] : SKIN, n = extra ? 5 : 4;
  for (let i = 0; i < n; i++) at((-6 + i * 12 / (n - 1)) * side, -5, (-.32 + i * .64 / (n - 1)) * side, () => { const l = [11, 14, 13.5, 11, 9][i]; box(-2.3, -l, 4.6, l + 4, 2.3); fill(lin(-2, 0, 3, 0, t[0], t[1], t[2])); stroke('rgba(60,25,12,.55)', .6); });
  at(8 * -side, 1, -.95 * side, () => { box(-2.6, -11, 5.2, 14, 2.6); fill(t[1]); stroke('rgba(60,25,12,.55)', .6); });
  box(-8, -7, 16, 16, 6); fill(lin(-8, -7, 8, 9, t[0], t[1], t[2])); c.beginPath(); c.moveTo(-5, 1); c.quadraticCurveTo(0, -3, 6, -1); stroke('rgba(110,55,35,.4)', .8);
}
function restHand(x, y, side, glove, extra) { // ладонь лежит на столе
  const t = glove ? ['#ffffff', '#cfd4d8', '#838b92'] : SKIN;
  at(x, y, 0, () => { c.scale(side, 1); push(() => { c.filter = 'blur(1.5px)'; oval(4, 6, 17, 4); fill('rgba(0,0,0,.5)'); });
    for (let i = extra ? 4 : 3; i >= 0; i--) at(4 + (i === 0 ? 0 : 1), -2 + i * 2.5, .1 + i * .1, () => { box(-2, -2.3, 16 - Math.abs(i - 1) * 2, 4.8, 2.4); fill(lin(0, -2, 0, 3, t[0], t[1], t[2])); stroke('rgba(60,25,12,.55)', .6); });
    box(-9, -7, 17, 14, 6); fill(lin(-4, -7, 0, 8, t[0], t[1], t[2])); stroke('rgba(60,25,12,.4)', .6); });
}
function torso(wear) {
  const k = LOOK[wear], [l, m, d] = k.cloth;
  if (wear === 'halloween') { c.beginPath(); c.moveTo(74, 262); c.quadraticCurveTo(70, 190, 100, 176); c.lineTo(84, 128); c.quadraticCurveTo(110, 150, 130, 172); c.lineTo(178, 172); c.quadraticCurveTo(200, 150, 224, 128); c.lineTo(208, 176); c.quadraticCurveTo(238, 190, 234, 262); c.closePath(); fill(lin(84, 130, 220, 250, '#8d2f8f', '#4b1550', '#1c0820')); stroke('#12040f', 1); }
  box(142, 148, 24, 34, 8); fill(lin(142, 0, 166, 0, ...SKIN)); push(() => { c.filter = 'blur(2px)'; oval(155, 156, 15, 8); fill('rgba(50,18,8,.6)'); });
  c.beginPath(); c.moveTo(136, 170); c.bezierCurveTo(118, 174, 102, 176, 94, 190); c.bezierCurveTo(88, 206, 96, 232, 100, 270); c.lineTo(208, 270); c.bezierCurveTo(212, 232, 220, 206, 214, 190); c.bezierCurveTo(206, 176, 190, 174, 172, 170); c.quadraticCurveTo(154, 184, 136, 170); c.closePath();
  fill(lin(100, 170, 210, 262, l, m, m, d)); stroke('rgba(15,10,8,.6)', .8);
  for (const [x0, y0, x1, y1] of [[112, 196, 122, 236], [197, 196, 186, 238], [130, 206, 136, 246], [178, 204, 172, 240]]) { c.beginPath(); c.moveTo(x0, y0); c.quadraticCurveTo((x0 + x1) / 2 + 4, (y0 + y1) / 2, x1, y1); stroke('rgba(0,0,0,.2)', 1.6); }
  const collar = (col, edge) => { for (const s of [-1, 1]) { c.beginPath(); c.moveTo(154 + s * 14, 166); c.lineTo(154 + s * 24, 178); c.lineTo(154 + s * 13, 192); c.lineTo(154, 178); c.closePath(); fill(col); stroke(edge, .8); } };
  const bib = () => { c.beginPath(); c.moveTo(138, 176); c.quadraticCurveTo(154, 187, 170, 176); c.bezierCurveTo(182, 192, 186, 214, 184, 238); c.quadraticCurveTo(170, 243, 156, 237); c.quadraticCurveTo(140, 244, 124, 237); c.bezierCurveTo(123, 212, 128, 192, 138, 176); c.closePath(); fill(lin(128, 180, 184, 236, '#fffdf5', '#ece6d8', '#b8b0a0')); stroke('rgba(90,80,65,.5)', .7);
    for (const x of [140, 155, 169]) { c.beginPath(); c.moveTo(154 + (x - 154) * .5, 186); c.quadraticCurveTo(x, 206, x + (x - 154) * .4, 236); stroke('rgba(120,108,90,.28)', 1.3); }
    for (let i = 0; i < 9; i++) sauceBlob(136 + H(i + 70) * 38, 194 + H(i + 71) * 36, 1 + H(i + 72) * 4, 1 + H(i + 73) * 3, i); };
  if (wear === 'santa') { c.fillStyle = '#17120f'; c.fillRect(95, 238, 118, 12); box(143, 235, 23, 18, 3); stroke('#e0b13c', 3); fur([[154, 180], [154, 236]], 7); fur([[128, 176], [154, 188], [181, 176]], 8); }
  else if (wear === 'chef') { for (const s of [-1, 1]) for (let i = 0; i < 4; i++) { oval(154 + s * 13, 198 + i * 13, 2.3); fill(rad(153 + s * 13, 197 + i * 13, 3, '#fff', '#8b9197')); } c.beginPath(); c.moveTo(134, 168); c.quadraticCurveTo(154, 184, 174, 168); c.lineTo(178, 178); c.quadraticCurveTo(154, 196, 130, 178); c.closePath(); fill(lin(130, 170, 178, 190, '#e04a35', '#a01d14')); c.beginPath(); c.moveTo(154, 184); c.lineTo(146, 206); c.lineTo(155, 199); c.lineTo(163, 206); c.closePath(); fill('#b72a1c'); }
  else if (wear === 'space') { oval(154, 174, 40, 13); fill(lin(114, 170, 194, 176, '#f6f7f8', '#8a9299')); oval(154, 171, 32, 9); fill('#262c31'); box(130, 200, 48, 28, 4); fill('#59636b'); stroke('#2d3338', 1); ['#e8702a', '#3fb27f', '#e6c33c', '#4a86d8'].forEach((q, i) => { box(134 + i * 11, 204, 7, 6, 1.5); fill(q); }); box(134, 214, 40, 9, 1.5); fill('#141a1f'); for (const s of [-1, 1]) { c.beginPath(); c.moveTo(154 + s * 34, 188); c.lineTo(154 + s * 40, 262); stroke('#e8702a', 5); } }
  else if (wear === 'halloween') { collar('#1a141f', '#6d5a80'); c.beginPath(); c.moveTo(154, 186); c.lineTo(146, 180); c.lineTo(146, 193); c.lineTo(162, 180); c.lineTo(162, 193); c.closePath(); fill('#e07a1f'); bib(); }
  else { collar(l, d); bib(); }
}
function fur(points, w) { c.lineCap = 'round'; for (let j = 1; j < points.length; j++) { const [a, b] = [points[j - 1], points[j]], d = Math.hypot(b[0] - a[0], b[1] - a[1]), n = Math.max(2, Math.round(d / 4)); for (let i = 0; i <= n; i++) { const x = lerp(a[0], b[0], i / n), y = lerp(a[1], b[1], i / n), r = w * (.75 + H(i + j * 7) * .35); oval(x, y, r); fill(rad(x - r * .3, y - r * .4, r * 1.5, '#ffffff', '#ece8e0', '#b8b3ab')); } } }

// ---------------------------------------------------------------- головные уборы (координаты маски)
function hatFront(wear, svc, t) {
  const top = FACE[svc].top, sway = Math.sin(t * 2.4) * 2;
  if (wear === 'santa') {
    sprite('beard-' + svc, -80, -20, 160, 130, () => { // борода: пряди от щёк к кончику, рот остаётся открытым
      const my = FACE[svc].mouth[1], shape = k => { c.beginPath(); c.moveTo(-41 * k, my - 14); c.bezierCurveTo(-50 * k, my + 22, -30 * k, my + 52 * k, 0, my + 62 * k); c.bezierCurveTo(30 * k, my + 52 * k, 50 * k, my + 22, 41 * k, my - 14); c.bezierCurveTo(30, my - 4, 26, my + 17, 0, my + 18); c.bezierCurveTo(-26, my + 17, -30, my - 4, -41 * k, my - 14); c.closePath(); };
      push(() => { c.translate(2, 5); c.filter = `blur(${3 * Q}px)`; shape(1); fill('rgba(0,0,0,.45)'); });
      shape(1); fill(lin(-30, my, 30, my + 55, '#ffffff', '#ebe7e1', '#b3aca3'));
      c.lineCap = 'round'; for (let i = 0; i < 230; i++) { const a = Math.PI * (.02 + .96 * H(i + 2)), r0 = 20 + H(i + 31) * 24, x = Math.cos(a) * r0 * 1.05, y = my + 1 + Math.sin(a) * r0, l = 9 + H(i + 12) * 13, w = Math.cos(a) * 5;
        c.beginPath(); c.moveTo(x, y); c.bezierCurveTo(x + w, y + l * .3, x + w * .2 + (H(i) - .5) * 9, y + l * .7, x * .86 + (H(i + 5) - .5) * 7, y + l); stroke(i % 3 ? 'rgba(255,255,255,.85)' : 'rgba(150,140,130,.45)', 1.1 + H(i + 4) * 1.3); }
      for (const s of [-1, 1]) { c.beginPath(); c.moveTo(0, my - 15); c.bezierCurveTo(s * 12, my - 22, s * 26, my - 14, s * 36, my - 1); c.bezierCurveTo(s * 26, my - 4, s * 12, my - 5, 0, my - 10); c.closePath(); fill(lin(0, my - 20, 0, my, '#ffffff', '#cfc9c1')); for (let i = 0; i < 9; i++) { c.beginPath(); c.moveTo(s * (2 + i * 2), my - 15 + i * .4); c.quadraticCurveTo(s * (14 + i * 2), my - 15, s * (22 + i * 1.5), my - 5); stroke('rgba(150,140,130,.35)', .7); } }
    });
    c.beginPath(); c.moveTo(-42, top + 8); c.bezierCurveTo(-34, top - 36, 6, top - 50, 34, top - 36); c.bezierCurveTo(58, top - 26, 66, top - 4, 68 + sway, top + 24); c.bezierCurveTo(58, top + 2, 50, top - 6, 42, top + 8); c.closePath(); fill(lin(-40, top - 40, 60, top + 10, '#ee5145', '#b81d1f', '#6a0d14')); stroke('#4d080d', .8);
    c.beginPath(); c.moveTo(20, top - 34); c.quadraticCurveTo(36, top - 16, 40, top); stroke('rgba(0,0,0,.25)', 2.5);
    fur([[-44, top + 8], [-20, top + 1], [0, top - 1], [22, top + 1], [44, top + 8]], 9); const x = 69 + sway, y = top + 29; for (let i = 0; i < 9; i++) { const a = i / 9 * TAU; oval(x + Math.cos(a) * 5, y + Math.sin(a) * 5, 5); fill(rad(x - 3, y - 4, 15, '#fff', '#c5c0b9')); }
  } else if (wear === 'halloween') {
    oval(3, top + 10, 68, 12, -.05); fill('#07050a'); oval(0, top + 7, 68, 12, -.05); fill(lin(-60, top, 60, top + 14, '#57466b', '#2a2036', '#100b16'));
    c.beginPath(); c.moveTo(-33, top + 6); c.bezierCurveTo(-22, top - 14, -14, top - 32, 4, top - 42); c.lineTo(34 + sway, top - 38); c.bezierCurveTo(22, top - 26, 28, top - 12, 34, top + 5); c.quadraticCurveTo(0, top + 15, -33, top + 6); c.closePath(); fill(lin(-30, top - 40, 34, top, '#63517a', '#2f243d', '#120c19')); stroke('#0a070d', .8);
    c.beginPath(); c.moveTo(-32, top + 4); c.quadraticCurveTo(0, top + 13, 33, top + 3); c.lineTo(29, top - 8); c.quadraticCurveTo(0, top + 1, -27, top - 7); c.closePath(); fill(lin(-30, 0, 30, 0, '#f29a35', '#c25d10')); box(-7, top - 5, 14, 12, 2); stroke('#ffe08a', 2.4);
  } else if (wear === 'chef') {
    for (const [x, y, r] of [[-26, -21, 19], [0, -30, 23], [27, -21, 19], [-10, -16, 18], [14, -14, 18]]) { oval(x, top + y, r); fill(rad(x - 7, top + y - 9, r * 1.7, '#ffffff', '#eceef0', '#a9afb5')); }
    box(-34, top - 14, 68, 24, 4); fill(lin(-34, 0, 34, 0, '#ffffff', '#e6e9eb', '#a0a7ad')); for (let i = -4; i < 5; i++) { c.beginPath(); c.moveTo(i * 7.4, top - 12); c.lineTo(i * 7.4, top + 8); stroke('rgba(90,100,110,.25)', 1); }
    const my = FACE[svc].mouth[1] - 13; for (const s of [-1, 1]) { c.beginPath(); c.moveTo(0, my); c.bezierCurveTo(s * 10, my - 7, s * 18, my + 7, s * 30, my - 5); c.bezierCurveTo(s * 24, my + 14, s * 8, my + 8, 0, my + 3); c.closePath(); fill(lin(0, my - 6, 0, my + 8, '#5b3a22', '#1f0f06')); }
  } else if (wear === 'space') {
    oval(0, 6, 92, 88); fill(rad(-20, -20, 130, 'rgba(190,230,255,.03)', 'rgba(170,215,255,.07)', 'rgba(150,205,255,.3)')); stroke('rgba(215,240,255,.75)', 1.8);
    c.lineCap = 'round'; c.beginPath(); c.ellipse(0, 6, 80, 76, 0, Math.PI * 1.08, Math.PI * 1.42); stroke('rgba(255,255,255,.65)', 5); c.beginPath(); c.ellipse(0, 6, 80, 76, 0, Math.PI * 1.46, Math.PI * 1.5); stroke('rgba(255,255,255,.65)', 5); c.beginPath(); c.ellipse(0, 6, 82, 78, 0, .2, .7); stroke('rgba(255,255,255,.22)', 3);
  } else if (wear === 'birthday') {
    c.beginPath(); c.moveTo(-34, top + 14); c.quadraticCurveTo(-46, 30, -14, 48); stroke('rgba(255,255,255,.55)', .8);
    at(-6, top + 6, -.14, () => { poly([[-23, 2], [2, -44], [25, 2]]); fill(lin(-22, 0, 24, 0, '#6bd0e8', '#2f8fc4', '#17507a')); push(() => { poly([[-23, 2], [2, -44], [25, 2]]); c.clip(); for (let i = 0; i < 5; i++) { c.beginPath(); c.moveTo(-30, -2 - i * 11); c.lineTo(30, -14 - i * 11); stroke(i % 2 ? '#ffe36b' : '#f2688f', 4); } }); c.beginPath(); c.ellipse(1, 2, 24, 4.5, 0, 0, Math.PI); stroke('#ffe9a3', 2.5); for (let i = 0; i < 11; i++) { const a = i / 11 * TAU; c.beginPath(); c.moveTo(2, -44); c.lineTo(2 + Math.cos(a) * 9, -44 + Math.sin(a) * 8); stroke(['#ffe36b', '#f2688f', '#8ff0c0'][i % 3], 2); } });
  }
}

// ---------------------------------------------------------------- инструменты: рабочий конец в (0, 0), рукоять вниз по +y
const metal = (w = 6) => lin(-w, 0, w, 0, '#f7fafc', '#b9c3cb', '#6d7881'), wood = (w = 4) => lin(-w, 0, w, 0, '#e3b070', '#b27a3e', '#6b4119');
const TOOLS = {
  fork: { grip: 50, draw(o) { const n = o.finger ? 5 : 4; for (let i = 0; i < n; i++) { const x = -6 + i * 12 / (n - 1); box(x - 1, -8, 2, 20, 1); fill(metal(7)); } c.beginPath(); c.moveTo(-7, 9); c.quadraticCurveTo(-7, 21, -2, 25); c.lineTo(-2, 34); c.lineTo(2, 34); c.lineTo(2, 25); c.quadraticCurveTo(7, 21, 7, 9); c.closePath(); fill(metal(7)); stroke('rgba(40,48,55,.5)', .5); c.beginPath(); c.moveTo(-1.8, 30); c.lineTo(-3.6, 76); c.quadraticCurveTo(0, 82, 3.6, 76); c.lineTo(1.8, 30); c.closePath(); fill(metal(4)); stroke('rgba(40,48,55,.5)', .5); } },
  chopsticks: { grip: 52, draw(o) { for (const a of o.finger ? [-.09, .05, .19] : [-.07, .08]) at(0, 0, a, () => { c.beginPath(); c.moveTo(-1, -5); c.lineTo(-2.4, 88); c.lineTo(2.4, 88); c.lineTo(1, -5); c.closePath(); fill(lin(-2, 0, 2, 0, '#d8553c', '#8f1f16')); stroke('rgba(40,8,4,.6)', .5); c.fillStyle = '#e8bf52'; c.fillRect(-2.4, 74, 4.8, 3); }); } },
  ladle: { grip: 60, load: false, draw(o) { box(-2.2, 8, 4.4, 92, 2); fill(metal(3)); stroke('rgba(40,48,55,.5)', .5); at(0, 0, -(o.angle ?? 0), () => { c.beginPath(); c.moveTo(-18, -3); c.bezierCurveTo(-17, 20, 17, 20, 18, -3); c.closePath(); fill(lin(-18, 0, 18, 8, '#f2f6f9', '#aab5bd', '#59646c')); oval(0, -3, 18, 5.5); fill('#77828b'); if (o.load > .02) { oval(0, -2.6, 16.5 * o.load, 4.6 * o.load); fill(lin(0, -7, 0, 3, '#ec5337', '#a81c0d')); oval(-5, -4, 4, 1); fill('rgba(255,205,190,.7)'); } stroke('rgba(255,255,255,.3)', .8); }); } },
  wrench: { grip: 56, draw() { c.beginPath(); c.moveTo(-5, 18); c.lineTo(-4.5, 78); c.arc(0, 82, 8, Math.PI * .8, Math.PI * .2, true); c.lineTo(5, 18); c.closePath(); fill(lin(-6, 0, 6, 0, '#e5ebef', '#97a3ac', '#4d5860')); stroke('#39424a', .7); c.beginPath(); c.moveTo(-6, -7); c.bezierCurveTo(-18, -4, -18, 18, -5, 22); c.lineTo(5, 22); c.bezierCurveTo(18, 18, 18, -4, 6, -7); c.lineTo(6, 6); c.lineTo(0, 10); c.lineTo(-6, 6); c.closePath(); fill(lin(-15, 0, 15, 0, '#f0f5f8', '#98a4ad', '#4a555d')); stroke('#39424a', .7); box(-1.7, 30, 3.4, 34, 1.6); fill('rgba(40,50,58,.35)'); } },
  pitchfork: { grip: 74, draw() { box(-3.4, 32, 6.8, 120, 3); fill(wood(4)); stroke('rgba(40,20,5,.5)', .6); c.lineCap = 'round'; c.beginPath(); c.moveTo(-18, 6); c.quadraticCurveTo(-18, 26, 0, 28); c.quadraticCurveTo(18, 26, 18, 6); stroke('#3f484f', 5); stroke('#aab5bd', 3); for (const x of [-18, -6, 6, 18]) { c.beginPath(); c.moveTo(x, Math.abs(x) > 10 ? 8 : 25); c.lineTo(x * .92, -14); stroke('#3f484f', 4.2); stroke('#c3ccd3', 2.4); } box(-4.5, 26, 9, 14, 2); fill(metal(5)); } },
  plunger: { grip: 62, draw() { box(-3, 20, 6, 84, 3); fill(wood(4)); stroke('rgba(40,20,5,.5)', .6); c.beginPath(); c.moveTo(-19, 0); c.bezierCurveTo(-20, 18, -8, 16, -6, 27); c.lineTo(6, 27); c.bezierCurveTo(8, 16, 20, 18, 19, 0); c.closePath(); fill(lin(-18, 0, 18, 0, '#e2604a', '#a92b1f', '#560f0b')); stroke('#3e0906', .7); oval(0, 0, 19, 5); fill('#6b140e'); stroke('#d2523f', 1.4); } },
  racket: { grip: 84, draw() { c.beginPath(); c.moveTo(-9, 41); c.lineTo(-2.5, 62); c.moveTo(9, 41); c.lineTo(2.5, 62); stroke('#c23a2c', 3.4); box(-3.6, 60, 7.2, 40, 3); fill(lin(-4, 0, 4, 0, '#4a4a52', '#1c1c20')); push(() => { oval(0, 16, 21, 28); c.clip(); for (let i = -5; i <= 5; i++) { c.beginPath(); c.moveTo(i * 4.4, -14); c.lineTo(i * 4.4, 46); c.moveTo(-24, 16 + i * 5.4); c.lineTo(24, 16 + i * 5.4); stroke('rgba(245,245,230,.8)', .7); } }); oval(0, 16, 21, 28); stroke('#7d1b12', 5); stroke('#e0513f', 3.2); } },
  rake: { grip: 78, draw() { box(-2.8, 34, 5.6, 110, 2.5); fill(wood(4)); c.lineCap = 'round'; for (let i = -4; i <= 4; i++) { c.beginPath(); c.moveTo(0, 40); c.lineTo(i * 6, 2); c.quadraticCurveTo(i * 6.6, -5, i * 6 - 1, -8); stroke('#2c5a37', 2.8); stroke('#69b57b', 1.5); } c.beginPath(); c.moveTo(-14, 18); c.quadraticCurveTo(0, 12, 14, 18); stroke('#3a7a4a', 2); box(-4, 32, 8, 13, 2); fill(metal(5)); } },
  bottle: { grip: 34, load: false, draw(o) { ketchupBottle(0, 0, o.fill ?? 0, true); } },
  candycane: { grip: 56, draw() { const d = () => { c.beginPath(); c.moveTo(0, 92); c.lineTo(0, 14); c.bezierCurveTo(0, -12, -26, -10, -23, 10); }; c.lineCap = 'round'; d(); stroke('#7b1013', 9); stroke('#fdfaf5', 7.6); push(() => { c.setLineDash([6, 8]); c.lineCap = 'butt'; d(); stroke('#d2262a', 7.6); }); push(() => { c.translate(-1.8, 0); d(); stroke('rgba(255,255,255,.6)', 1.1); }); } },
  broom: { grip: 84, draw() { box(-2.8, 38, 5.6, 110, 2.5); fill(wood(4)); c.beginPath(); c.moveTo(-5, 44); c.bezierCurveTo(-18, 26, -20, 8, -17, -12); c.lineTo(17, -12); c.bezierCurveTo(20, 8, 18, 26, 5, 44); c.closePath(); fill(lin(-18, 0, 18, 0, '#e2b45a', '#a8742a', '#5e3b10')); for (let i = 0; i < 26; i++) { const x = -16 + H(i + 6) * 32; c.beginPath(); c.moveTo(x * .25, 40); c.quadraticCurveTo(x * 1.05, 20, x, -14 - H(i) * 5); stroke(i % 2 ? '#f0cd80' : '#6b4413', .9); } box(-9, 26, 18, 4, 2); fill('#a3261c'); } },
  hands: { grip: 20, draw() { } },
};
/** Прозрачная бутылка. up: носиком к началу координат, для руки; иначе стоит донышком в (x, y). */
function ketchupBottle(x, y, level, up = false) {
  push(() => { c.translate(x, y); if (up) c.translate(0, 78); // тело: от -56 до 0, носик до -78
    const body = () => { c.beginPath(); c.moveTo(-17, -3); c.quadraticCurveTo(-17, 0, -13, 0); c.lineTo(13, 0); c.quadraticCurveTo(17, 0, 17, -3); c.lineTo(17, -42); c.bezierCurveTo(17, -52, 9, -54, 8, -59); c.lineTo(-8, -59); c.bezierCurveTo(-9, -54, -17, -52, -17, -42); c.closePath(); };
    body(); fill(lin(-17, 0, 17, 0, 'rgba(255,235,225,.30)', 'rgba(255,220,210,.10)', 'rgba(255,220,210,.22)'));
    push(() => { body(); c.clip(); if (level > 0) { const h = 58 * level; if (up) { c.fillStyle = lin(-17, 0, 17, 0, '#8d150a', '#dd3a20', '#c22a14', '#7d1208'); c.fillRect(-20, -59, 40, h); oval(0, -59 + h, 17, 2.2); fill('#ef6a4b'); } else { c.fillStyle = lin(-17, 0, 17, 0, '#8d150a', '#dd3a20', '#c22a14', '#7d1208'); c.fillRect(-20, -h, 40, h + 1); oval(0, -h, 17, 2.6); fill('#ef6a4b'); } }
      for (let i = 0; i < 6; i++) { c.beginPath(); c.ellipse(-9 + H(i + 80) * 18, -10 - H(i + 81) * 44, 1.4, 3, 0, 0, TAU); fill('rgba(170,30,15,.4)'); } });
    body(); stroke('rgba(255,240,232,.8)', 1.3); c.lineCap = 'round'; c.beginPath(); c.moveTo(-12.5, -8); c.lineTo(-12.5, -40); stroke('rgba(255,255,255,.6)', 2.2);
    box(-10, -65, 20, 7, 2); fill(lin(-10, 0, 10, 0, '#ff6a4e', '#c92a16', '#7c1409')); poly([[-5, -65], [-1.8, -78], [1.8, -78], [5, -65]]); fill(lin(-5, 0, 5, 0, '#ff7f64', '#c92a16', '#7c1409'));
  });
}

// ---------------------------------------------------------------- комната
function room(wear) {
  sprite('room-' + wear, -40, -20, FW + 80, FH + 40, () => {
    const night = wear === 'halloween', space = wear === 'space';
    c.fillStyle = night ? lin(0, 0, 0, 230, '#1c1030', '#3a1c4a', '#1a0d1f') : space ? lin(0, 0, 0, 230, '#4a545d', '#69757f', '#2f373e') : wear === 'chef' ? lin(0, 0, 0, 230, '#3f5b58', '#6d8a7e', '#33453f') : lin(0, 0, 0, 230, '#2c3b3f', '#4d5c56', '#2a2f2b'); c.fillRect(-40, -20, 400, 320);
    push(() => { c.filter = `blur(${1.6 * Q}px)`;
      if (space) { for (let i = 0; i < 7; i++) { box(-38 + i * 58, -18, 54, 240, 6); fill(lin(0, 0, 0, 220, '#8b98a2', '#5c6973', '#39434b')); } }
      else if (!night) { for (let j = 0; j < 9; j++) for (let i = 0; i < 12; i++) { box(-38 + i * 34 + (j % 2) * 17, 10 + j * 19, 32, 17, 2); fill(`rgba(255,244,220,${.05 + H(i * 3 + j) * .07})`); } }
      const win = (x, y, w, h, sky) => { box(x - 5, y - 5, w + 10, h + 10, 3); fill(night ? '#160c1c' : '#c9b79a'); c.fillStyle = sky; c.fillRect(x, y, w, h); };
      if (space) { oval(50, 80, 50, 50); fill('#2b333a'); push(() => { oval(50, 80, 42, 42); c.clip(); c.fillStyle = '#04060f'; c.fillRect(0, 0, 120, 140); for (let i = 0; i < 40; i++) { oval(10 + H(i) * 90, 38 + H(i + 5) * 90, .5 + H(i + 9)); fill('#fff'); } oval(34, 130, 62, 62); fill(rad(20, 90, 80, '#a9e2ff', '#3c8bd0', '#0e3a78')); oval(30, 88, 18, 6, .3); fill('rgba(255,255,255,.75)'); oval(58, 100, 14, 8, .5); fill('rgba(110,170,90,.8)'); }); for (let i = 0; i < 4; i++) { box(246, 40 + i * 24, 46, 16, 3); fill(['#2f8f6a', '#c98d2f', '#2f6f9f', '#a33d33'][i]); } }
      else if (night) { win(14, 30, 74, 92, lin(0, 30, 0, 120, '#23264f', '#5a3a6a')); oval(56, 62, 18); fill(rad(52, 58, 22, '#fffbe0', '#f4e4a0', '#d9b95c')); c.fillStyle = '#160c1c'; c.fillRect(49, 30, 4, 92); c.fillRect(14, 74, 74, 4); }
      else { win(12, 34, 70, 88, wear === 'santa' ? lin(0, 30, 0, 120, '#0e1c3a', '#2f4a7a') : lin(0, 30, 0, 120, '#27324f', '#a8674a', '#e09a58')); c.fillStyle = '#c9b79a'; c.fillRect(45, 34, 4, 88); c.fillRect(12, 74, 70, 4);
        c.fillStyle = '#5d3f26'; c.fillRect(226, 84, 90, 6); c.fillRect(226, 132, 90, 6); [['#b2452c', 232, 58, 14], ['#d9b04a', 250, 62, 12], ['#5f7f58', 268, 54, 13], ['#e6dccb', 286, 64, 15], ['#d9b04a', 234, 108, 15], ['#7c4a30', 256, 104, 12], ['#c5ccc9', 274, 110, 18]].forEach(([q, x, y, w]) => { box(x, y, w, (y < 90 ? 84 : 132) - y, 3); fill(q); }); } });
    // Лампа: главный свет сцены.
    if (!night && !space) push(() => { c.filter = `blur(${1.1 * Q}px)`; c.fillStyle = '#1b1712'; c.fillRect(215, -20, 1.6, 40); c.beginPath(); c.moveTo(198, 34); c.quadraticCurveTo(202, 18, 216, 18); c.quadraticCurveTo(230, 18, 234, 34); c.closePath(); fill('#8f2e1c'); oval(216, 34, 14, 4); fill('#fff2c4'); });
    push(() => { c.globalCompositeOperation = 'screen'; c.fillStyle = night ? rad(56, 62, 150, 'rgba(180,160,90,.4)', 'rgba(90,60,120,.14)', 'rgba(0,0,0,0)') : space ? rad(150, 0, 220, 'rgba(190,220,255,.35)', 'rgba(0,0,0,0)') : rad(216, 40, 190, 'rgba(255,205,120,.62)', 'rgba(255,160,80,.16)', 'rgba(0,0,0,0)'); c.fillRect(-40, -20, 400, 320); });
    if (wear === 'santa') { push(() => { c.filter = `blur(${1.2 * Q}px)`; for (let j = 0; j < 4; j++) { const w = 26 + j * 13, y = 88 + j * 30; poly([[288 - w, y + 34], [288, y - 18], [288 + w, y + 34]]); fill(lin(260, y, 320, y + 30, '#3d8a55', '#1c5233', '#0d2c1b')); } }); for (let i = 0; i < 18; i++) { const y = 96 + H(i) * 118, x = 288 + (H(i + 4) - .5) * (y - 66) * .85; oval(x, y, 3.4); fill(rad(x - 1, y - 1, 4.6, '#fff', ['#ff5c4a', '#ffd35c', '#6cc5ff'][i % 3], '#5a1a10')); } }
    if (wear === 'halloween') { for (const [x, y, s] of [[118, 32, 1], [232, 44, 1.3], [264, 92, .8], [96, 70, .7]]) at(x, y, (H(x) - .5) * .5, () => { c.scale(s, s); c.beginPath(); c.moveTo(0, 3); c.quadraticCurveTo(-5, -5, -15, -4); c.quadraticCurveTo(-11, 0, -12, 5); c.quadraticCurveTo(-7, 1, -4, 6); c.lineTo(0, 9); c.lineTo(4, 6); c.quadraticCurveTo(7, 1, 12, 5); c.quadraticCurveTo(11, 0, 15, -4); c.quadraticCurveTo(5, -5, 0, 3); fill('#0b0610'); });
      c.lineCap = 'round'; for (let i = 0; i < 6; i++) { const a = Math.PI / 2 + i * Math.PI / 10; c.beginPath(); c.moveTo(312, 14); c.lineTo(312 + Math.cos(a) * 74, 14 + Math.sin(a) * 74); stroke('rgba(230,225,240,.32)', .7); } for (let r = 16; r < 74; r += 13) { c.beginPath(); for (let i = 0; i < 6; i++) { const a = Math.PI / 2 + i * Math.PI / 10; c.lineTo(312 + Math.cos(a) * r * (i % 2 ? .95 : 1), 14 + Math.sin(a) * r); } stroke('rgba(230,225,240,.32)', .7); } }
    if (wear === 'birthday') { c.beginPath(); c.moveTo(-10, 24); c.quadraticCurveTo(150, 60, 322, 22); stroke('#efe6d0', 1); for (let i = 0; i < 15; i++) { const k = (i + .5) / 15, x = lerp(-10, 322, k), y = 24 + 34 * 4 * k * (1 - k) * .52; poly([[x - 8, y], [x + 8, y + .5], [x, y + 17]]); fill(['#f2688f', '#ffd95c', '#5fc7e4', '#8fd97a'][i % 4]); } for (const [x, y, q] of [[34, 118, '#e64a5e'], [62, 98, '#ffcc4a'], [276, 112, '#4fb4e0']]) { c.beginPath(); c.moveTo(x, y + 26); c.quadraticCurveTo(x + 8, y + 60, x - 2, 214); stroke('rgba(255,255,255,.5)', .7); oval(x, y, 19, 24); fill(rad(x - 7, y - 9, 34, '#ffffff', q, '#3b1a20')); poly([[x - 3, y + 27], [x, y + 23], [x + 3, y + 27]]); fill(q); } }
  });
}
function garland(t) { c.beginPath(); c.moveTo(-10, 18); c.quadraticCurveTo(80, 50, 160, 20); c.quadraticCurveTo(240, 50, 322, 18); stroke('#17301f', 1.6); for (let i = 0; i < 16; i++) { const k = (i % 8 + .5) / 8, x = (i < 8 ? -10 : 160) + k * 166, y = 19 + 64 * k * (1 - k), on = (i + Math.floor(t * 1.5)) % 3 !== 0, q = ['#ff5a45', '#ffd45a', '#5fd58a', '#63b8ff'][i % 4]; if (on) push(() => { c.globalCompositeOperation = 'screen'; oval(x, y + 3, 11); fill(rad(x, y + 3, 11, q, 'rgba(0,0,0,0)')); }); oval(x, y + 3, 2.4, 3.4); fill(on ? q : '#3a3a34'); } }
function snowOn(t) { push(() => { c.beginPath(); c.rect(12, 34, 70, 88); c.clip(); for (let i = 0; i < 34; i++) { const y = 34 + (H(i) * 88 + t * (9 + H(i + 3) * 9)) % 88; oval(12 + (H(i + 8) * 70 + Math.sin(t + i) * 3 + 70) % 70, y, .8 + H(i + 2) * .8); fill('rgba(255,255,255,.85)'); } c.fillStyle = 'rgba(201,183,154,.9)'; c.fillRect(45, 34, 4, 88); c.fillRect(12, 74, 70, 4); }); }
/** Одна праздничная мелочь на столе между бутылкой и салатником. */
function decor(wear, w, h) {
  if (!['halloween', 'birthday', 'santa'].includes(wear)) return;
  push(() => { c.translate(w, h); c.scale(.62, .62); sprite('decor-' + wear, -40, -45, 80, 80, () => {
    if (wear === 'halloween') at(0, 0, 0, () => { for (const [x, r] of [[-15, 14], [15, 14], [-7, 16], [7, 16], [0, 15]]) { oval(x, 0, r, 19); fill(lin(x - r, -10, x + r, 12, '#ffab3d', '#dc6a12', '#7d2f06')); } box(-3, -26, 6, 10, 2); fill('#4f7a33'); push(() => { c.shadowColor = '#ffcf4a'; c.shadowBlur = 8 * Q; poly([[-15, -4], [-9, -11], [-4, -4]]); fill('#ffe27a'); poly([[4, -4], [9, -11], [15, -4]]); fill('#ffe27a'); poly([[-16, 3], [-9, 6], [-6, 3], [0, 7], [6, 3], [9, 6], [16, 3], [9, 13], [-9, 13]]); fill('#ffe27a'); }); });
    if (wear === 'birthday') at(0, 12, 0, () => { box(-24, -18, 48, 22, 4); fill(lin(-24, 0, 24, 0, '#fff3e2', '#e2b7a0')); c.beginPath(); c.moveTo(-24, -14); for (let i = 0; i < 6; i++) c.quadraticCurveTo(-20 + i * 8, -2 - (i % 2) * 5, -16 + i * 8, -14); c.lineTo(24, -19); c.lineTo(-24, -19); c.closePath(); fill('#e26a8a'); for (const x of [-13, 0, 13]) { box(x - 1.3, -32, 2.6, 14, 1); fill('#7ac7e8'); oval(x, -36, 2, 4); fill(rad(x, -35, 4, '#fffbd0', '#ff9a2e')); } });
    if (wear === 'santa') at(4, 12, 0, () => { box(-22, -26, 34, 28, 2); fill(lin(-22, 0, 12, 0, '#3f9a5d', '#1b5a35')); c.fillStyle = '#e23b32'; c.fillRect(-8, -26, 6, 28); c.fillRect(-22, -15, 34, 5); for (const s of [-1, 1]) { oval(-5 + s * 7, -29, 7, 3.6, s * -.4); stroke('#e23b32', 2.6); } });
  }); });
}

// ---------------------------------------------------------------- актёр в действии
/* Один цикл на две камеры. Рука всегда видна не больше чем в одной из них:
   0 вошла к салатнику, .15-.27 черпает, .33 соус, .45 ушла | .38 появилась у едока, .60 укус, .74-.92 ушла вниз, дальше жуёт. */
const HOLD = { foot: [-.45, -.12], ladle: [-.7, -1.05], bottle: [-1.3, -2.5], hands: [-.6, -1.1], racket: [-.4, -.75] }; // углы: внизу и у рта
const chewing = u => u > .7 ? Math.abs(Math.sin((u - .7) * 26)) * (1 - span(u, .9, 1)) : 0;
/** Правая камера. Рисуется в зеркале, поэтому рука приходит слева, со стороны салатника. */
function toMouth(u, tool, m) {
  const k = span(u, .4, .58) * (1 - span(u, .73, .93)), hit = u > .57 && u < .72 ? Math.sin((u - .57) / .15 * Math.PI) * 5 : 0, [a0, a1] = HOLD[tool] ?? [-.45, -.98];
  return { x: lerp(222, m[0] + 9 - hit, k) + Math.sin(k * Math.PI) * 14, y: lerp(312, m[1] + 1, k), a: lerp(a0, a1, k), load: u < .63 ? 1 : 0, open: span(u, .42, .56) * (1 - span(u, .64, .7)), chew: chewing(u), slurp: u > .62 && u < .92 ? 1 - (u - .62) / .3 : 0, seen: u > .4 && u < .93 };
}
/** Рука у салатника. b: x середины, rim высота края, top высота макарон. Над краем рукоять лежит почти плоско, чтобы не лезть на числа. */
function toBowl(u, tool, b) {
  const k = span(u, 0, .1) * (1 - span(u, .38, .46)), dip = span(u, .08, .16) * (1 - span(u, .25, .33)), dig = u > .15 && u < .27 ? Math.sin((u - .15) / .12 * Math.PI * 3) * 6 : 0;
  const deep = tool === 'ladle' ? b.rim + 6 : Math.max(b.top + 9, b.rim), flat = tool === 'foot' ? -1.5 : -1.72, down = tool === 'foot' ? -1.15 : tool === 'ladle' ? -2 : -2.55;
  return { x: lerp(b.x + 170, b.x + dig, k), y: lerp(b.rim - 9, deep, dip), a: lerp(flat, down, dip) + dig * .02, load: u < .17 ? 0 : clamp((u - .17) / .08), dip, seen: u < .46 && tool !== 'bottle' };
}
/** Рука с инструментом у салатника; соус на порции появляется после струи из бутылки. */
function scoop(o, b) {
  const { u = 0, sauce, pasta } = o, tool = o.tool ?? 'fork', m = portion(toBowl(u, tool, b), { ...o, tool }); if (!m.seen) return;
  const wet = u > .33; if (tool === 'ladle') m.load = wet ? m.load * clamp(.4 + sauce) : 0;
  if (tool !== 'ladle' && pasta > .1 && m.load > .5 && u > .26 && u < .36) for (let i = 0; i < 4; i++) strand(() => { c.moveTo(b.x - 16 + i * 9, b.top + 3); c.quadraticCurveTo(lerp(b.x, m.x, .5), b.top + 6, m.x - 4 + i * 2, m.y + 5); }, 'plain', 2.2); // тянутся следом
  reach(m, [m.x + 124, m.y + 16], { ...o, tool, sauce: wet ? sauce : 0, kind: sauce > .02 && !wet ? 'plain' : undefined, hip: [m.x + 150, m.y + 60] }, -1);
}
function hanging(x, y, n, len, kind, t, seed = 0) { for (let i = 0; i < n; i++) { const xx = x + (i - (n - 1) / 2) * 3.1, l = len * (.55 + H(i + seed) * .6), w = Math.sin(t * 5 + i) * 2.5; strand(() => { c.moveTo(xx, y); c.bezierCurveTo(xx - 5, y + l * .35, xx + 6 + w, y + l * .6, xx - 2 + w, y + l); }, kind, 2.4); } }
function food(m, kind, sauce, t, big) {
  if (m.load <= .02) return; const k = m.load * (big ? 1.45 : 1);
  hanging(m.x, m.y + 3, Math.round(5 * k), 30 * k, kind, t, 4); nest(m.x, m.y, 13 * k, 10 * k, kind, 11, 8);
  if (sauce > .02) sauceBlob(m.x - 1, m.y - 5 * k, 7 * k, 3.6 * k, 2); if (sauce > .3) drop(m.x + 4, m.y + 26 * k + (t * 30) % 14, 1.7);
}
function leg(m, hip, bend) {
  const cs = Math.cos(m.a), sn = Math.sin(m.a), put = (x, y) => [m.x + x * cs - y * sn, m.y + x * sn + y * cs], ankle = put(20, 40), knee = elbowOf(hip, ankle, 78, 74, bend);
  const cloth = ['#5b6b86', '#36425a', '#171d2a']; limb(hip, knee, 21, 16, cloth); limb(knee, ankle, 16, 10, cloth); folds(knee, ankle, 12); folds(hip, knee, 15);
  at(m.x, m.y, m.a, () => { limb([19, 34], [16, 44], 8, 8, ['#fffaf0', '#dcd5c6', '#958d7d']); c.beginPath(); c.moveTo(3, -6); c.bezierCurveTo(14, -10, 17, 2, 18, 14); c.lineTo(28, 30); c.quadraticCurveTo(29, 40, 24, 46); c.lineTo(4, 50); c.closePath(); fill(lin(2, 0, 28, 20, '#f0574a', '#b8231f', '#620d10')); stroke('#3f0709', .8);
    box(-3, -8, 8, 60, 4); fill(lin(-3, 0, 5, 0, '#ffffff', '#c9c2b4')); stroke('#6b6558', .6); c.fillStyle = '#8b8475'; for (let i = 0; i < 11; i++) c.fillRect(-3.6, -4 + i * 5, 2.2, 2.4); c.lineCap = 'round'; for (let i = 0; i < 4; i++) { c.beginPath(); c.moveTo(12 + i * 2, 8 + i * 5.5); c.lineTo(20 + i * 2, 5 + i * 5.5); stroke('#fff', 1.7); } });
}
/** layer: 'back' = тело и маска, 'front' = руки, инструмент и еда. Между ними стоит стол. */
/** Рука (или нога) с инструментом и едой. Общая для обеих камер, поэтому они не могут разойтись. */
function reach(m, S, o, bend = 1) {
  const { tool, wear, t = 0, sauce, pasta, bad = [] } = o, glove = LOOK[wear].glove, extra = bad.includes('finger'), kind = o.kind ?? (sauce > .3 ? 'wet' : sauce > .02 ? 'plain' : 'dry');
  if (tool === 'foot') { leg(m, o.hip, bend); push(() => { c.translate(m.x - 4, m.y + 4); c.scale(.72, .72); food({ ...m, x: 0, y: 0 }, kind, sauce, t); }); return; }
  const T = TOOLS[tool], cs = Math.cos(m.a), sn = Math.sin(m.a), shake = tool === 'bottle' ? Math.sin(t * 26) * 3 : 0, h = [m.x - sn * T.grip, m.y + cs * T.grip + shake];
  const { u: dir } = arm(S, h, bend, wear, 50, 50), side = dir[0] * cs + dir[1] * sn < 0 ? 1 : -1;
  if (tool === 'hands') { const a = Math.atan2(m.y - h[1], m.x - h[0]) + Math.PI / 2; at(h[0], h[1], a, () => { c.scale(1.25, 1.25); openHand(1, glove, extra); }); food(m, kind, sauce, t); at(h[0], h[1], a, () => { for (const x of extra ? [-11, -5.6, -.2, 5.2] : [-9, -3, 3]) { box(x, -21 - Math.abs(x) * .1, 5.2, 18, 2.6); fill(glove ? '#dfe3e6' : lin(x, 0, x + 5, 0, ...SKIN)); stroke('rgba(60,25,12,.5)', .6); } }); return; }
  at(h[0], h[1], m.a, () => fist(side, false, glove));
  at(m.x, m.y + shake, m.a, () => T.draw({ load: m.load, angle: m.a, finger: extra, fill: sauce < .02 ? 0 : sauce }));
  at(h[0], h[1], m.a, () => fist(side, true, glove, extra));
  if (T.load !== false) food(m, kind, sauce, t, ['pitchfork', 'racket', 'rake', 'broom'].includes(tool));
  if (tool === 'bottle' && sauce > .02) drop(m.x - 2, m.y + 6 + (t * 44) % 24, 2.1);
}
const portion = (m, o) => { if (o.tool !== 'ladle') m.load *= o.pasta < .01 ? 0 : clamp(.35 + o.pasta * 1.3); return m; }; // порция не больше того, что осталось
/** Правая камера: едок по пояс, без стола. */
function actor(o) {
  const { hero: svc, wear, u = 0, t = 0, sauce = 1, pasta = 1, pose, bad = [] } = o, glove = LOOK[wear].glove, has = id => bad.includes(id), f = FACE[svc], breath = Math.sin(t * 1.7) * .8;
  const hx = HEAD.x, hy = HEAD.y + breath + (pose ? 0 : Math.sin(u * TAU) * 1.6) + (pose === 'idle' ? 3 : pose === 'wait' ? 6 : 0), kind = sauce > .3 ? 'wet' : sauce > .02 ? 'plain' : 'dry', blink = (t + .4) % 3.7 < .14 ? 1 : 0;
  const tool = o.tool ?? 'fork', m = portion(toMouth(u, tool, [2 * HEAD.x - hx - f.mouth[0], hy + f.mouth[1]]), { ...o, tool, pasta }), jump = has('mouth') && u > .5; // рот удирает прямо перед укусом
  const SL = [103, 194], SR = [205, 194], hang = (S, q) => { const h = [S[0] + q * 20, 330]; arm(S, h, q > 0 ? -1 : 1, wear, 74, 70); };
  torso(wear);
  if (pose !== 'cheer') { if (pose !== 'unmask') hang(SR, 1); if (pose || !m.seen) hang(SL, -1); }
  // Пока рука у салатника, едок смотрит туда же: вниз и влево.
  const gaze = m.seen ? [clamp((2 * HEAD.x - m.x - hx) / 40, -1, 1), clamp((m.y - hy) / 60, -1, 1)] : u < .5 ? [-1, .8] : [0, .2];
  const face = { open: m.open, chew: m.chew, look: gaze, lid: Math.max(blink, .08), mess: sauce > .02 ? .9 : 0, swap: has('eyes'), jump, poked: u > .57 && u < .74 ? 1 : undefined };
  if (pose === 'idle') Object.assign(face, { open: 0, chew: 0, look: [Math.sin(t * .35) * .5, .25], lid: blink || .42, mess: .4 });
  if (pose === 'wait') Object.assign(face, { open: .06, chew: 0, look: [-.9, .9], lid: blink || .3, mess: .2 });
  if (pose === 'cheer') Object.assign(face, { open: .8 + .2 * Math.sin(t * 9), chew: 0, look: [0, -.8], lid: 0, mess: .4 });
  const head = (x, y, a, e = face) => at(x, y, a, () => { mask(svc, e); hatFront(wear, svc, t); });
  if (pose === 'unmask') {
    const k = ease((u - .15) / .5); head(hx, hy, 0, { ...face, open: .1, chew: 0, look: [1, -.3], lid: .1, mess: 0, jump: false });
    const x = lerp(hx, 200, k), y = lerp(hy, 62, k) - Math.sin(k * Math.PI) * 26, h = [x + 12, y + 50];
    if (k > .02) { at(x, y, k * .5, () => { c.scale(.86, .86); mask(svc, { open: 0, look: [0, 0], lid: .2, mess: .3 }); hatFront(wear, svc, t); }); arm(SR, h, 1, wear, 54, 54); at(h[0], h[1], 0, () => fist(1, true, glove)); } else hang(SR, 1);
    return;
  }
  if (pose === 'cheer') { head(hx, hy, Math.sin(t * 6) * .05); for (const [q, S] of [[-1, SL], [1, SR]]) { const h = [154 + q * (72 + Math.sin(t * 7 + q) * 4), 96 + Math.cos(t * 7) * 4]; arm(S, h, q < 0 ? -1 : 1, wear, 52, 58); at(h[0], h[1], q * .15, () => openHand(q, glove, false)); } return; }
  head(hx, hy, pose === 'idle' ? .05 : pose === 'wait' ? Math.sin(t * .8) * .03 - .04 : Math.sin(u * TAU) * .035);
  if (pose) return;
  if (has('through') && pasta > .01) hanging(hx - 26, hy - 40, 4, 34, kind, t, 9);
  const at0 = jump ? [f.eyes[1][0] - 1, f.eyes[1][1] + 1] : f.mouth;
  if (m.slurp > 0 && pasta > .01 && !['ladle', 'bottle'].includes(tool)) hanging(hx + at0[0], hy + at0[1] + 3, 4, 34 * m.slurp, kind, t, 2);
  if (m.seen) push(() => { c.translate(2 * HEAD.x, 0); c.scale(-1, 1); reach(m, SR, { ...o, tool, sauce, pasta, hip: [236, 304] }); });
  if (tool === 'ladle' && u > .5 && u < .74) for (let i = 0; i < 4; i++) drop(2 * HEAD.x - m.x - 8 + i * 5, m.y + 14 + ((t * 40 + i * 9) % 30), 1.8);
}
function rainOf(u, w, h, n) { for (let i = 0; i < n; i++) { const y = -40 + (u * 1.9 - H(i) * .8) * (h + 110), x = 10 + H(i + 3) * (w - 20); if (y < -30 || y > h + 20) continue; at(x, y, H(i + 5) * 6 + u * 5, () => { if (i % 5 === 0) nest(0, 0, 11, 9, 'plain', 8, i); else strand(() => { c.moveTo(-13, 0); c.bezierCurveTo(-5, -9, 5, 9, 13, 0); }, 'plain', 2.6); }); } }

// ---------------------------------------------------------------- фильм целиком
let noise;
function grain(t, k) { if (!noise) { noise = document.createElement('canvas'); noise.width = noise.height = 256; const q = noise.getContext('2d'), d = q.createImageData(256, 256); for (let i = 0; i < d.data.length; i += 4) { const v = H(i * .37) * 255; d.data[i] = d.data[i + 1] = d.data[i + 2] = v; d.data[i + 3] = 255; } q.putImageData(d, 0, 0); }
  push(() => { c.globalCompositeOperation = 'overlay'; c.globalAlpha = k; const n = Math.floor(t * 12); for (let y = -1; y < 3; y++) for (let x = -1; x < 3; x++) c.drawImage(noise, x * 128 + H(n) * 90, y * 128 + H(n + 5) * 90, 128, 128); }); }
function text(s, x, y, size, color, align = 'left', weight = 600) { c.font = `${weight} ${size}px "Segoe UI", sans-serif`; c.textAlign = align; c.fillStyle = color; c.fillText(s, x, y); }
function setPiece(o) {
  const { wear, t } = o; room(wear); if (wear === 'santa') { snowOn(t); garland(t); }
  if (o.pose === 'gone') { // стул пуст, маска висит на спинке
    box(92, 150, 124, 150, 14); fill(lin(92, 0, 216, 0, '#7d5030', '#4a2a17')); stroke('#24130a', 1); for (let i = 0; i < 4; i++) { box(106 + i * 26, 168, 16, 130, 5); fill('#1c110a'); }
    push(() => { c.filter = 'blur(4px)'; oval(160, 160, 58, 50); fill('rgba(0,0,0,.5)'); }); at(150, 142, -.14 + Math.sin(t * .6) * .012, () => { mask(o.hero, { open: 0, look: [0, .8], lid: .72 }); hatFront(wear, o.hero, t); }); return;
  }
  push(() => { if (SCENE.services[o.svc].flip) { c.translate(0, FH - 8); c.scale(1, -1); } // вниз головой, но рука по-прежнему со стороны посуды
    actor(o); if (o.event === 'refillWeek') rainOf(o.u, FW, FH, 46); });
}
root.ART = { FW, FH, HEAD, TOOLS, LOOK, FACE, clamp, ease, H,
  use(ctx) { c = ctx; }, push, at, scoop, decor, rainOf, ketchupBottle, text, room, actor, setPiece, grain, hanging, strand, nest, sauceBlob, drop, oval, box, fill, stroke, lin, rad, poly, garland, snowOn, mask, sprite, Q };
})(globalThis);
