// Проверяет scene.js и вписывает из него таблицы в SPEC.md. Запуск: node build.mjs; только проверка: node build.mjs --check
import fs from 'node:fs';
import './scene.js';
const here = new URL('.', import.meta.url), read = f => fs.readFileSync(new URL(f, here), 'utf8').replaceAll('\r\n', '\n');
const S = globalThis.SCENE, R = globalThis.RULES, bad = [], ok = (test, text) => test || bad.push(text);
const shots = Object.entries(S.phrases).flatMap(([set, all]) => all.flatMap(p => p.shots.map((s, i) => ({ set, p, i, ...s }))));

// --- проверки
const why = (kind, list) => Object.entries(list).forEach(([id, v]) => ok(v.why?.trim(), `${kind} ${v.id ?? id}: не сказано зачем (why)`));
for (const kind of ['tempo', 'cameras', 'tools', 'states', 'events', 'glitches', 'costumes', 'services', 'heroes']) why(kind, S[kind]);
Object.values(S.phrases).flat().forEach(p => ok(p.why, `фраза ${p.id}: нет why`));
for (const s of shots) {
  const at = `${s.p.id}, план ${s.i + 1}`;
  ok(s.why && s.does, `${at}: нужны does и why`);
  ok(S.cameras[s.cam], `${at}: нет камеры ${s.cam}`);
  ok(S.tools[s.tool]?.drawn, `${at}: инструмент ${s.tool} не нарисован`);
  ok(s.i === 0 || s.cam !== 'mouth' || s.p.shots[s.i - 1].cam !== 'mouth', `${at}: два сверхкрупных плана подряд`);
}
const art = read('art.js');
for (const [id, t] of Object.entries(S.tools)) if (t.drawn) {
  ok(id === 'foot' || new RegExp(`\\n  ${id}: \\{ grip`).test(art), `инструмент ${id}: нет рисунка в art.js`);
  ok(shots.some(s => s.tool === id) || S.costumes.some(k => k.tool === id), `инструмент ${id} нарисован, но нигде не используется`);
}
S.tempo.forEach((t, i) => { ok(t.shot >= 1, `темп ${t.id}: план короче 1 с`); ok(!i || t.from > S.tempo[i - 1].from, 'темпы идут не по возрастанию'); });
for (const st of S.states) ok(!st.phrases || S.phrases[st.phrases], `состояние ${st.id}: нет набора ${st.phrases}`);
for (const k of S.costumes) ok(new RegExp(`\\n  ${k.id}: +\\{ cloth`).test(art), `костюм ${k.id}: нет в LOOK (art.js)`);
ok(S.costumes.at(-1).id === 'none', 'обычный костюм должен стоять последним');
// Каждое состояние достижимо и порядок верен.
const d = { known: true, week: 58, short: 71, working: true, age: null, pace: .3 };
for (const [want, x] of [['nodata', { known: false, week: 0 }], ['week0', { week: 0, short: 0 }], ['short0', { short: 0, age: 500 }], ['stale', { age: 500, working: false }], ['idle', { working: false, week: 5 }], ['lowWeek', { week: 5, short: 5 }], ['lowShort', { short: 5 }], ['eat', {}]])
  ok(R.state({ ...d, ...x }).id === want, `правило состояний: ожидалось ${want}, вышло ${R.state({ ...d, ...x }).id}`);
for (const [day, want] of [['2026-12-19', 'none'], ['2026-12-20', 'santa'], ['2027-01-07', 'santa'], ['2027-01-08', 'none'], ['2026-10-25', 'chef'], ['2026-10-26', 'halloween'], ['2026-11-02', 'none']])
  ok(R.costume(new Date(day + 'T12:00')).id === want, `костюм на ${day}: ожидался ${want}`);
for (const [v, want] of [[71, '71.0'], [70.95, '71.0'], [70.9, '70.9'], [70, '70.0'], [69.99, '70.0'], [.1, '0.1'], [100, '100.0']]) { const q = R.drum(v), got = `${q.whole}.${q.tenth}`; ok(got === want && q.roll < .3, `счётчик: ${v} показан как ${got}`); }
for (const id of Object.keys(S.services)) { ok(S.heroes[id], `services.${id}: нет обычного едока`); ok(R.hero({ svc: id }) === id && R.hero({ svc: id, hero: 'кто-то' }) === id && R.hero({ svc: id, hero: 'cat' }) === 'cat', `hero: неверный едок ${id}`); }
for (const [m, want] of [[10080, '7 дн'], [4940, '3 дн 10 ч'], [1440, '1 дн'], [1439, '23 ч 59 мин'], [134, '2 ч 14 мин'], [60, '1 ч'], [59.2, '1 ч'], [4.1, '5 мин'], [-3, '0 мин']]) ok(R.wait(m) === want, `wait: ${m} показано как ${R.wait(m)}`);
for (const [l, e, want, fine] of [[71, 45, 'запас 26%', true], [46, 63.3, 'перебор 17%', false], [50, 50, 'ровно', true], [48, 50, 'ровно', true], [47, 50, 'перебор 3%', false]]) { const b = R.balance(l, e); ok(b.text === want && b.ok === fine, `balance: ${l}/${e} дал ${b.text}`); }
// Плавное убывание: не растёт само, не уходит ниже ответа больше чем на 0,9 и не рисует ноль без подтверждения.
{ let x = 71, low = x, up = false; for (let i = 0; i < 600; i++) { const y = R.glide(x, 71, 1.5, .1); up ||= y > x; x = y; low = Math.min(low, x); } ok(!up && low >= 70.1 - 1e-9 && low < 70.2, `glide: дошёл до ${low}`);
  ok(R.glide(1, 1, 5, 60) >= .1, 'glide: показал ноль раньше сервиса'); ok(R.glide(5, 0, 1, .1) === 0, 'glide: сервис сказал 0'); ok(Math.abs(R.glide(71, 71, .3, 60) - 70.7) < 1e-9, 'glide: темп неверный');
  x = 3; for (let i = 0; i < 60; i++) x = R.glide(x, 100, 0, .1); ok(x === 100, 'glide: после сброса не наполнился'); x = 70.5; for (let i = 0; i < 50; i++) x = R.glide(x, 69, .3, .1); ok(x <= 69, 'glide: не догнал ответ'); }
if (bad.length) { console.error('Ошибки в сценарии:\n- ' + bad.join('\n- ')); process.exit(1); }

// --- таблицы
const n = v => String(v).replace('.', ','), row = r => `| ${r.join(' | ')} |`, table = (head, rows) => [row(head), row(head.map(() => '---')), ...rows.map(row)].join('\n');
const day = v => v.split('-').reverse().join('.');
const parts = {
  states: table(['№', 'Состояние', 'Когда', 'Слева', 'Справа', 'Зачем так'], S.states.map((s, i) => [i + 1, `**${s.name}** \`${s.id}\``, s.when, s.table, s.film, s.why])),
  events: table(['Событие', 'Когда', 'Длина', 'Что видно', 'Зачем'], Object.entries(S.events).map(([id, e]) => [`**${e.name}** \`${id}\``, e.when, n(e.seconds) + ' с', e.film, e.why])),
  tempo: table(['Темп', 'От, %/мин', 'План', 'Глюков на план', 'Зачем'], S.tempo.map(t => [`**${t.name}** \`${t.id}\``, n(t.from), n(t.shot) + ' с', t.glitches, t.why])),
  phrases: Object.entries(S.phrases).map(([set, all]) => `**Набор \`${set}\`**\n\n` + all.map(p => `*${p.id}. ${p.name}.* ${p.why}\n\n` + table(['План', 'Чем', 'Камера', 'Что делает', 'Зачем этот план здесь'], p.shots.map((s, i) => [i + 1, S.tools[s.tool].name, S.cameras[s.cam].name, s.does, s.why]))).join('\n\n')).join('\n\n'),
  cameras: table(['Камера', 'Увеличение', 'Зачем'], Object.entries(S.cameras).map(([id, k]) => [`${k.name} \`${id}\``, '×' + n(k.zoom), k.why])),
  tools: table(['Инструмент', 'Нарисован', 'Зачем'], Object.entries(S.tools).map(([id, t]) => [`${t.name} \`${id}\``, t.drawn ? 'да' : 'идея', t.why])),
  costumes: table(['Костюм', 'Даты', 'На актёре', 'Комната', 'Свой инструмент', 'Зачем'], S.costumes.map(k => [`**${k.name}** \`${k.id}\``, k.from ? (k.from === k.to ? day(k.from) : `${day(k.from)}–${day(k.to)}`) : '—', k.wear, k.room, k.tool ? S.tools[k.tool].name : '—', k.why])),
  glitches: table(['Глюк', 'С какого темпа', 'Зачем'], Object.entries(S.glitches).map(([id, g]) => [`${g.name} \`${id}\``, S.tempo[g.level].name, g.why])),
  heroes: table(['Едок', 'Рисунок', 'Зачем'], Object.values(S.heroes).map(h => [h.name, h.draft ? 'черновик' : 'готов', h.why])),
  services: table(['Сервис', 'В виджете', 'Маска'], Object.values(S.services).map(s => [s.name, s.inWidget ? 'да' : 'нет', s.why])),
};
const old = read('SPEC.md'); let spec = old;
for (const [id, body] of Object.entries(parts)) {
  const re = new RegExp(`(<!-- ${id} -->\\n)[\\s\\S]*?(<!-- /${id} -->)`);
  if (!re.test(spec)) { console.error(`В SPEC.md нет места для таблицы ${id}`); process.exit(1); }
  spec = spec.replace(re, (_, a, b) => `${a}${body}\n${b}`);
}
if (process.argv.includes('--check')) { if (spec !== old) { console.error('SPEC.md отстал от scene.js: запустите node build.mjs'); process.exit(1); } }
else fs.writeFileSync(new URL('SPEC.md', here), spec);
console.log(`Сценарий в порядке: ${shots.length} планов, ${S.states.length} состояний, ${S.costumes.length} костюмов.`);
