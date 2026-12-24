// Phòng tranh sản phẩm: mỗi khung treo ảnh thật của một mặt hàng, đèn rọi càng sáng khi hồ sơ càng đủ. Mặt hàng cuối đứng trên bục xoay.
// data: [{ code, name, score, image }]
import {
  AdditiveBlending, BoxGeometry, CanvasTexture, Color, ConeGeometry, CylinderGeometry, DoubleSide, Group, InstancedMesh, LatheGeometry, Mesh, MeshBasicMaterial, MeshStandardMaterial,
  Object3D, PlaneGeometry, SphereGeometry, SpotLight, SRGBColorSpace, TorusGeometry, Vector2, Vector3,
} from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { RoundedBoxGeometry } from 'three/examples/jsm/geometries/RoundedBoxGeometry.js';
import { box, clamp, noise, normalsOf, paint, pixels, rnd } from './stage.js';

const WALL = -4.2;
// x, y, w, h của lòng tranh: treo so le như một bức tường salon
const SPOTS = [[-6.55, 3.05, 2.1, 1.6], [-3.55, 3.3, 2.7, 2.05], [-0.35, 2.95, 2.1, 1.6], [2.75, 3.35, 2.85, 2.15], [6.05, 3.0, 2.2, 1.68]];
const FONT = '"Be Vietnam Pro", Arial, sans-serif';

const loadImage = (src) => new Promise((done) => { if (!src) return done(null); const im = new Image(); im.crossOrigin = 'anonymous'; im.onload = () => done(im); im.onerror = () => done(null); im.src = src; });

/** Ảnh trên nền giấy vẽ; ảnh hỏng hoặc thiếu thì ghi rõ. */
function drawPicture(g, w, h, im) {
  g.fillStyle = '#f4f1ee'; g.fillRect(0, 0, w, h);
  if (im) { const k = Math.max(w / im.width, h / im.height); const dw = im.width * k; const dh = im.height * k; try { g.drawImage(im, (w - dw) / 2, (h - dh) / 2, dw, dh); } catch { /* ảnh không vẽ được */ } }
  else { g.strokeStyle = '#c4b3bf'; g.lineWidth = 3; g.setLineDash([14, 10]); g.strokeRect(34, 34, w - 68, h - 68); g.setLineDash([]); g.fillStyle = '#7e2066'; g.font = `600 ${h / 9}px ${FONT}`; g.textAlign = 'center'; g.fillText('Chưa có ảnh', w / 2, h / 2 + h / 30); }
}

function drawPlaque(g, w, h, it) {
  const m = g.createLinearGradient(0, 0, w, h); m.addColorStop(0, '#fffdf9'); m.addColorStop(1, '#efe8e2'); g.fillStyle = m; g.fillRect(0, 0, w, h);
  g.textBaseline = 'middle'; g.textAlign = 'right'; g.fillStyle = '#7e2066'; g.font = `700 ${h * 0.3}px ${FONT}`; const pct = `${Math.round(it.score)}%`; g.fillText(pct, w - 24, h * 0.43);
  const room = w - 78 - g.measureText(pct).width; const words = String(it.name || it.code).split(/\s+/); let size = h * 0.27; let lines; // tên đầy đủ, tối đa hai dòng, dài quá thì thu chữ
  do {
    g.font = `600 ${size}px ${FONT}`; lines = [''];
    for (const word of words) { const next = `${lines[lines.length - 1]} ${word}`.trim(); if (g.measureText(next).width > room && lines[lines.length - 1]) lines.push(word); else lines[lines.length - 1] = next; }
    size -= 2;
  } while ((lines.length > 2 || lines.some((l) => g.measureText(l).width > room)) && size > h * 0.13);
  g.textAlign = 'left'; g.fillStyle = '#2c1a27'; lines.slice(0, 3).forEach((l, i, a) => g.fillText(l, 26, h * 0.43 + (i - (a.length - 1) / 2) * size * 1.22));
  g.fillStyle = '#e0d5dc'; g.fillRect(26, h - 26, w - 52, 9); g.fillStyle = '#7e2066'; g.fillRect(26, h - 26, (w - 52) * clamp(it.score / 100, 0, 1), 9);
}

/** Sàn gỗ xương cá, lát kín và nối liền khi lặp: mỗi hàng bốn cột ván ngang rồi bốn cột ván dọc. */
function herringbone() {
  const w = 64; const l = w * 4; const S = l * 2; const tex = paint(S * 2, S * 2, (g) => {
    const plank = (x, y, turn) => {
      const v = rnd(); const tone = `rgb(${142 + v * 52},${103 + v * 42},${70 + v * 32})`; const lines = Array.from({ length: 13 }, () => [rnd() * w, rnd() * 9 - 4, rnd() * 9 - 4, 0.06 + rnd() * 0.2, 0.6 + rnd() * 1.7]); const knot = rnd() > 0.72 ? [30 + rnd() * (l - 60), 14 + rnd() * 36] : null;
      for (const dx of [0, -S * 2, S * 2]) for (const dy of [0, -S * 2, S * 2]) {
        g.save(); g.translate(x + dx, y + dy); if (turn) { g.translate(w, 0); g.rotate(Math.PI / 2); } g.fillStyle = '#4a321f'; g.fillRect(0, 0, l, w); g.fillStyle = tone; g.fillRect(1.2, 1.2, l - 2.4, w - 2.4);
        for (const [yy, a, c, o, t] of lines) { g.strokeStyle = `rgba(72,42,22,${o})`; g.lineWidth = t; g.beginPath(); g.moveTo(2, yy); g.bezierCurveTo(l * 0.3, yy + a, l * 0.6, yy + c, l - 2, yy + a / 2); g.stroke(); }
        if (knot) { g.strokeStyle = 'rgba(66,36,18,.5)'; for (let r = 2; r < 11; r += 2.6) { g.lineWidth = 1; g.beginPath(); g.ellipse(knot[0], knot[1], r * 1.8, r, 0, 0, 7); g.stroke(); } } g.restore();
      }
    };
    for (let ty = 0; ty < 2; ty++) for (let tx = 0; tx < 2; tx++) for (let k = 0; k < 8; k++) { plank(tx * S + k * w, ty * S + k * w, false); plank(tx * S + k * w, ty * S + (k + 1) * w, true); }
    for (let i = 0; i < 160; i++) { g.strokeStyle = `rgba(255,240,220,${0.03 + rnd() * 0.08})`; g.lineWidth = 0.7; const x = rnd() * S * 2; const y = rnd() * S * 2; g.beginPath(); g.moveTo(x, y); g.lineTo(x + rnd() * 90 - 45, y + rnd() * 90 - 45); g.stroke(); }
  }, { repeat: [3.2, 2.2] }); tex.rotation = Math.PI / 4; return tex;
}

export function build({ scene, key, lamp, redraw }) {
  key.color.set('#fff4ea'); key.intensity = 0.8; key.position.set(5.5, 14, 8); scene.environmentIntensity = 0.3;
  scene.traverse((o) => { if (o.isMesh && o.material.type === 'ShadowMaterial') o.visible = false; }); // phòng có sàn riêng
  const put = (geo, mat, parent = scene, cast = true) => { const m = new Mesh(geo, mat); m.castShadow = cast; m.receiveShadow = true; parent.add(m); return m; };
  const std = (o) => new MeshStandardMaterial(o);

  /* ---- phòng ---- */
  const grain = noise(256, 8, 5); const plasterN = normalsOf(grain, 256, 1.5, { repeat: [7, 2.6] });
  const plaster = std({ map: pixels(256, (i) => { const v = 196 + grain[i] * 44; return [v, v - 5, v - 3]; }, { repeat: [3, 1.2] }), normalMap: plasterN, roughness: 0.94 });
  put(new BoxGeometry(24, 7.2, 0.3).translate(0, 3.6, WALL - 0.15), plaster, scene, false);
  const left = put(new BoxGeometry(0.3, 7.2, 14).translate(-9.3, 3.6, 2.6), plaster, scene, false); left.material = plaster;
  const floorM = std({ map: herringbone(), roughness: 0.34, metalness: 0.05, transparent: true, opacity: 0.88 }); const floor = new Mesh(new PlaneGeometry(26, 18).rotateX(-Math.PI / 2).translate(0, 0, 4.6), floorM); floor.receiveShadow = true; scene.add(floor);
  const under = new Mesh(new PlaneGeometry(40, 30).rotateX(-Math.PI / 2).translate(0, -7.4, 4), new MeshBasicMaterial({ color: '#b9a99d' })); scene.add(under);
  const trim = std({ color: '#fbf8f6', roughness: 0.55 });
  put(mergeGeometries([box(24, 0.34, 0.12, 0, 0.17, WALL + 0.06), box(24, 0.05, 0.18, 0, 0.36, WALL + 0.09), box(24, 0.16, 0.26, 0, 6.6, WALL + 0.13), box(24, 0.08, 0.36, 0, 6.72, WALL + 0.18), box(0.12, 0.34, 14, -9.1, 0.17, 2.6)]), trim);
  const skyTex = paint(512, 256, (g, w, h) => { const l = g.createLinearGradient(0, 0, w, h); l.addColorStop(0, '#b9d3ea'); l.addColorStop(1, '#eef3f7'); g.fillStyle = l; g.fillRect(0, 0, w, h); for (let i = 0; i < 90; i++) { const x = rnd() * w; const y = rnd() * h; const r = 14 + rnd() * 46; const c = g.createRadialGradient(x, y, 0, x, y, r); c.addColorStop(0, 'rgba(255,255,255,.34)'); c.addColorStop(1, 'rgba(255,255,255,0)'); g.fillStyle = c; g.fillRect(x - r, y - r, r * 2, r * 2); } });
  // chân tường ốp ván
  const dado = [box(24, 0.09, 0.14, 0, 1.12, WALL + 0.07)]; for (let i = 0; i < 15; i++) { const x = -8.6 + i * 1.28; dado.push(box(1.02, 0.03, 0.05, x, 0.98, WALL + 0.02), box(1.02, 0.03, 0.05, x, 0.5, WALL + 0.02), box(0.03, 0.5, 0.05, x - 0.5, 0.74, WALL + 0.02), box(0.03, 0.5, 0.05, x + 0.5, 0.74, WALL + 0.02)); } put(mergeGeometries(dado), trim);
  // trần kính có đố, ánh trời lọt qua
  const bars = []; for (let i = 0; i < 13; i++) bars.push(box(0.09, 0.16, 8, -9 + i * 1.6, 7.1, -0.2)); for (let i = 0; i < 5; i++) bars.push(box(21, 0.16, 0.09, 0.6, 7.1, -4 + i * 1.9)); put(mergeGeometries(bars), std({ color: '#5b4a56', roughness: 0.6, metalness: 0.4 }), scene, false);
  scene.add(new Mesh(new PlaneGeometry(22, 8.4).rotateX(Math.PI / 2).translate(0.6, 7.22, -0.2), new MeshBasicMaterial({ map: skyTex })));

  /* ---- khung tranh ---- */
  const woodN = normalsOf(noise(128, 6, 4), 128, 2.2, { repeat: [3, 1] });
  const frameSkins = ['#33222c', '#a9803d', '#4b3024', '#7e2066', '#b08a47'].map((color, i) => std({ color, roughness: i % 3 === 1 ? 0.3 : 0.5, metalness: /a980|b08a/.test(color) ? 0.75 : 0.12, normalMap: woodN }));
  const mould = (w, h) => { const t = 0.17; const parts = []; for (const [o, z, k] of [[0, 0.05, 1], [0.05, 0.12, 0.55], [0.12, 0.09, 0.3]]) { const tt = t * k; const W = w + (t - o) * 2; const H = h + (t - o) * 2; parts.push(box(W, tt, z * 2, 0, H / 2 - tt / 2, z), box(W, tt, z * 2, 0, -H / 2 + tt / 2, z), box(tt, H, z * 2, -W / 2 + tt / 2, 0, z), box(tt, H, z * 2, W / 2 - tt / 2, 0, z)); } return mergeGeometries(parts); };
  const canvasTex = (w, h) => { const c = document.createElement('canvas'); c.width = w; c.height = h; const t = new CanvasTexture(c); t.colorSpace = SRGBColorSpace; t.anisotropy = 8; return t; };
  const beam = paint(8, 128, (g, w, h) => { const l = g.createLinearGradient(0, 0, 0, h); l.addColorStop(0, 'rgba(255,226,180,.5)'); l.addColorStop(0.5, 'rgba(255,240,214,.14)'); l.addColorStop(1, 'rgba(255,240,214,0)'); g.fillStyle = l; g.fillRect(0, 0, w, h); });
  const black = std({ color: '#241a21', roughness: 0.42, metalness: 0.65 }); const chrome = std({ color: '#d9d2d6', roughness: 0.22, metalness: 0.95 });
  put(mergeGeometries([box(16.6, 0.09, 0.13, 0, 6.2, WALL + 3.1), ...[-7, -3.5, 0, 3.5, 7].map((x) => box(0.05, 0.86, 0.05, x, 6.65, WALL + 3.1))]), black);

  const lights = SPOTS.map(([x, y, w, h], i) => { // đầu đèn rọi: thân, tản nhiệt, chụp, tay xoay
    const g = new Group(); g.position.set(x, 5.95, WALL + 3.1); scene.add(g); put(box(0.07, 0.28, 0.07, 0, 0.14, 0), black, g); const head = new Group(); g.add(head);
    const fins = []; for (let k = 0; k < 6; k++) fins.push(new CylinderGeometry(0.17, 0.17, 0.02, 24).translate(0, 0.16 + k * 0.045, 0)); put(mergeGeometries([new CylinderGeometry(0.15, 0.19, 0.42, 28).translate(0, -0.08, 0), new CylinderGeometry(0.21, 0.21, 0.08, 28).translate(0, -0.3, 0), ...fins]), black, head); put(new TorusGeometry(0.2, 0.018, 8, 32).rotateX(Math.PI / 2).translate(0, -0.34, 0), chrome, head);
    const cone = new Mesh(new ConeGeometry(1.05, 4, 36, 1, true).translate(0, -2.3, 0), new MeshBasicMaterial({ map: beam, transparent: true, blending: AdditiveBlending, depthWrite: false, side: DoubleSide, opacity: 0.3 })); head.add(cone);
    const glow = lamp(0, -0.38, 0, 0.9, '#ffe2b0', head); const s = new SpotLight('#ffe9cb', 40, 11, 0.42, 0.75, 1.6); s.position.copy(g.position); s.target.position.set(x, y, WALL); scene.add(s, s.target);
    return { g, head, cone, glow, s, aim: new Vector3(x, y - 0.1, WALL), power: 0, want: 0 };
  });

  const mirror = new Group(); mirror.scale.y = -1; scene.add(mirror); // hình phản chiếu dưới sàn bóng
  const works = SPOTS.map(([x, y, w, h], i) => {
    const g = new Group(); g.position.set(x, y, WALL + 0.03); g.userData.i = i; scene.add(g); const geo = mould(w + 0.44, h + 0.44); put(geo, frameSkins[i], g);
    put(new PlaneGeometry(w + 0.44, h + 0.44).translate(0, 0, 0.045), std({ color: '#d8d2cc', roughness: 0.95, normalMap: plasterN }), g, false); put(mergeGeometries([box(w + 0.05, 0.025, 0.02, 0, h / 2 + 0.012, 0.05), box(w + 0.05, 0.025, 0.02, 0, -h / 2 - 0.012, 0.05), box(0.025, h, 0.02, -w / 2 - 0.012, 0, 0.05), box(0.025, h, 0.02, w / 2 + 0.012, 0, 0.05)]), chrome, g, false);
    const pic = canvasTex(768, Math.round((768 * h) / w)); const art = put(new PlaneGeometry(w, h).translate(0, 0, 0.055), std({ map: pic, roughness: 0.7, color: '#c9c4c4' }), g, false);
    const label = canvasTex(1000, Math.round(920 / (w + 0.4))); const plate = put(new BoxGeometry(w + 0.4, 0.92, 0.05).translate(0, -h / 2 - 0.98, 0.09), [trim, trim, trim, trim, std({ map: label, roughness: 0.6, color: '#d6d0cf' }), trim], g);
    for (const sx of [-1, 1]) put(new CylinderGeometry(0.006, 0.006, 6.4 - y - h / 2, 6).translate(sx * w * 0.35, h / 2 + (6.4 - y - h / 2) / 2 + 0.2, 0.02), chrome, g, false);
    const twin = new Group(); twin.position.copy(g.position); mirror.add(twin); twin.add(new Mesh(geo, frameSkins[i]), new Mesh(art.geometry, new MeshBasicMaterial({ map: pic, color: '#a99aa2' })), new Mesh(plate.geometry, trim)); // mặt ngược trục y
    return { g, pic, label, twin, out: 0 };
  });

  /* ---- bục xoay ---- */
  const px = 3.48; const pz = 1.7; const stand = new Group(); stand.position.set(px, 0, pz); stand.scale.setScalar(0.76); stand.userData.i = 5; scene.add(stand);
  const stone = noise(256, 5, 5); const marble = std({ map: pixels(256, (i) => { const v = Math.abs(stone[i] - 0.5) * 2; const d = v < 0.09 ? 60 * (1 - v / 0.09) : 0; return [238 - d, 233 - d, 236 - d]; }), roughness: 0.28 });
  put(new RoundedBoxGeometry(1.9, 1.15, 1.9, 4, 0.05).translate(0, 0.62, 0), marble, stand); put(box(2.06, 0.09, 2.06, 0, 0.045, 0), black, stand);
  const plate = new Group(); plate.position.y = 1.2; stand.add(plate); put(new LatheGeometry([[0, 0], [0.86, 0], [0.9, 0.03], [0.9, 0.09], [0.84, 0.12], [0, 0.12]].map((p) => new Vector2(...p)), 72), chrome, plate); const ticks = []; for (let i = 0; i < 48; i++) ticks.push(box(0.012, 0.05, 0.02, 0, 0.06, 0.9).rotateY((i * Math.PI) / 24)); put(mergeGeometries(ticks), black, plate, false);
  const pkTop = std({ color: '#efe6df', roughness: 0.8 }); const pkPic = canvasTex(640, 640); const pkLabel = canvasTex(1000, 324); const pkSkin = std({ map: pkPic, roughness: 0.5 });
  const pack = put(new RoundedBoxGeometry(1.16, 1.16, 1.16, 3, 0.035).translate(0, 0.71, 0), pkSkin, plate); put(box(1.18, 0.012, 0.13, 0, 1.3, 0), std({ color: '#7e2066', roughness: 0.35 }), plate);
  put(new PlaneGeometry(1.79, 0.58).translate(0, 0.62, 0.955), std({ map: pkLabel, roughness: 0.5 }), stand, false); pkTop.dispose();
  const twinStand = new Group(); twinStand.position.set(px, 0, pz); twinStand.scale.setScalar(0.76); mirror.add(twinStand); twinStand.add(new Mesh(new BoxGeometry(1.9, 1.15, 1.9).translate(0, 0.62, 0), marble)); const twinPack = new Mesh(new BoxGeometry(1.16, 1.16, 1.16).translate(0, 1.91, 0), new MeshBasicMaterial({ map: pkPic, color: '#b7a7ae' })); twinStand.add(twinPack);

  /* ---- ghế nghỉ, dây chắn, cây ---- */
  const bench = new Group(); bench.position.set(-3.3, 0, 1.5); scene.add(bench); const leather = std({ color: '#7e2066', roughness: 0.48, normalMap: normalsOf(noise(128, 24, 2), 128, 1.2, { repeat: [5, 2] }) });
  for (let i = 0; i < 4; i++) put(new RoundedBoxGeometry(0.9, 0.24, 0.92, 4, 0.09).translate(-1.38 + i * 0.92, 0.56, 0), leather, bench); put(mergeGeometries([box(3.7, 0.07, 0.78, 0, 0.42, 0), ...[-1.6, 1.6].flatMap((x) => [box(0.06, 0.42, 0.06, x, 0.21, -0.32), box(0.06, 0.42, 0.06, x, 0.21, 0.32), box(0.06, 0.05, 0.7, x, 0.03, 0)])]), chrome, bench);
  const posts = [-7.6, -5.2, -2.8, -0.4]; const brass = std({ color: '#c79a4e', roughness: 0.25, metalness: 0.95 });
  put(mergeGeometries(posts.flatMap((x) => [new CylinderGeometry(0.17, 0.2, 0.05, 28).translate(x, 0.03, -2.5), new CylinderGeometry(0.025, 0.025, 0.92, 14).translate(x, 0.5, -2.5), new SphereGeometry(0.055, 18, 12).translate(x, 0.99, -2.5)])), brass);
  const sag = []; posts.slice(1).forEach((x, k) => { const a = posts[k]; let prev = null; for (let i = 0; i <= 16; i++) { const f = i / 16; const p = new Vector3(a + (x - a) * f, 0.92 - Math.sin(f * Math.PI) * 0.26, -2.5); if (prev) { const d = p.clone().sub(prev); sag.push(new CylinderGeometry(0.026, 0.026, d.length() * 1.08, 8).rotateZ(Math.atan2(-d.x, d.y)).translate((p.x + prev.x) / 2, (p.y + prev.y) / 2, -2.5)); } prev = p; } }); put(mergeGeometries(sag), leather);
  const pot = new Group(); pot.position.set(7.6, 0, -2.4); scene.add(pot); put(new LatheGeometry([[0, 0], [0.4, 0], [0.55, 0.75], [0.5, 0.78], [0.46, 0.7], [0, 0.68]].map((p) => new Vector2(...p)), 40), marble, pot);
  const leafG = new PlaneGeometry(0.34, 1.5, 3, 8); { const p = leafG.attributes.position; for (let i = 0; i < p.count; i++) { const f = (p.getY(i) + 0.75) / 1.5; p.setXYZ(i, p.getX(i) * Math.sin(Math.min(1, f * 1.04) * Math.PI) ** 0.7, f * 1.5, -f * f * 0.75 + Math.abs(p.getX(i)) * 0.35); } leafG.computeVertexNormals(); }
  const leaves = new InstancedMesh(leafG, std({ color: '#3d6a45', roughness: 0.55, side: DoubleSide }), 34); const o = new Object3D(); for (let i = 0; i < 34; i++) { o.position.set(0, 0.7 + (i % 5) * 0.09, 0); o.rotation.set(-0.12 - rnd() * 0.75, i * 2.4, 0, 'YXZ'); o.scale.setScalar(0.75 + rnd() * 0.6); o.updateMatrix(); leaves.setMatrixAt(i, o.matrix); } leaves.castShadow = true; pot.add(leaves);

  let token = 0; const warm = new Color('#ffd9a6'); const white = new Color('#fff8ee'); const to = new Vector3();
  const tone = (s) => 14 + 0.62 * clamp(s, 0, 100); let used = 0;
  return {
    eye: [0.2, 2.75, 10.6], look: [0, 2.95, -4], fov: 31, aspect: 1.72, sway: 1.5, hot: [...works.map((w) => w.g), stand],
    setData(list = []) {
      const mine = ++token; const items = (list || []).slice(0, 6); used = items.length;
      const wall = items.length > 5 ? items.slice(0, 5) : items; const star = items[5];
      works.forEach((w, i) => { const it = wall[i]; w.g.visible = w.twin.visible = !!it; lights[i].want = it ? tone(it.score) : 0; if (!it) return; const c = w.label.image; drawPlaque(c.getContext('2d'), c.width, c.height, it); w.label.needsUpdate = true; loadImage(it.image).then((im) => { if (mine !== token) return; const p = w.pic.image; drawPicture(p.getContext('2d'), p.width, p.height, im); w.pic.needsUpdate = true; redraw(); }); });
      stand.visible = twinStand.visible = !!star; if (star) { const c = pkLabel.image; drawPlaque(c.getContext('2d'), c.width, c.height, star); pkLabel.needsUpdate = true; loadImage(star.image).then((im) => { if (mine !== token) return; const p = pkPic.image; drawPicture(p.getContext('2d'), p.width, p.height, im); pkPic.needsUpdate = true; redraw(); }); }
    },
    update(t, dt, { open, live, mouse }) {
      const e = 1 - Math.pow(0.92, dt); const round = used ? (t * 0.45) % Math.max(1, Math.min(used, 5)) : 0;
      lights.forEach((l, i) => { // đèn sáng dần từ trái sang, rồi một vệt sáng lần lượt dừng ở từng bức
        const near = Math.max(0, 1 - Math.abs(round - i - 0.5) * 1.3); const on = clamp(t * 1.6 - i * 0.55, 0, 1); const goal = l.want * on * (open === i ? 1.75 : 1 + near * 0.55); l.power += (goal - l.power) * e; l.s.intensity = l.power * 0.42; l.s.color.copy(warm).lerp(white, open === i ? 1 : 0);
        to.copy(l.aim); to.x += Math.sin(t * 0.7 + i * 1.9) * 0.22 + (live ? mouse.x * 0.5 : 0); to.y += Math.cos(t * 0.55 + i) * 0.12 + (live ? mouse.y * 0.3 : 0); l.s.target.position.copy(to); to.sub(l.g.position); l.head.rotation.set(Math.atan2(to.z, -to.y) * -1, 0, Math.atan2(to.x, -to.y), 'ZXY'); l.cone.material.opacity = l.power / 420; l.glow.material.opacity = clamp(l.power / 60, 0, 1);
      });
      works.forEach((w, i) => { w.out += ((open === i ? 1 : 0) - w.out) * e; w.g.position.z = WALL + 0.03 + w.out * 0.55; w.g.rotation.y = w.out * mouse.x * 0.12; w.twin.position.z = w.g.position.z; });
      const spin = t * 0.42 + (open === 5 ? Math.sin(t * 2) * 0.1 : 0) + mouse.x * 0.5; plate.rotation.y = spin; twinPack.rotation.y = spin; pack.position.y = open === 5 ? 0.12 + Math.sin(t * 2.4) * 0.05 : 0; leaves.rotation.y = Math.sin(t * 0.5) * 0.02; redraw();
    },
  };
}
