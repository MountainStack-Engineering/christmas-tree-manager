// Browserfreie Prüfung des Entwurfs zu Issue 32 (Rollenrechte).
// Aufruf aus dem Wurzelverzeichnis: node openspec/changes/issue-32-rechte-je-rolle/mockup-check.mjs
// Lädt die Skripte "rights-model" und "rights-view" aus mockup.html ohne DOM, spielt die
// synthetischen Abläufe durch und gleicht Katalog, Startbelegung, Szenarien und Inventar
// mit proposal.md, den Spezifikationen unter specs/, work-packages.json und dem Quelltext unter src/ ab.
import { existsSync, readFileSync, readdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const dir = dirname(fileURLToPath(import.meta.url));
const root = join(dir, '..', '..', '..');
const read0 = f => readFileSync(join(dir, f), 'utf8').replace(/\r\n?/g, '\n');
const html = read0('mockup.html');
const proposal = read0('proposal.md');
const capabilities = readdirSync(join(dir, 'specs')).sort();
const deltas = Object.fromEntries(capabilities.map(c => [c, read0(join('specs', c, 'spec.md'))]));
// Gesamttext für Textprüfungen: Vorschlag und alle Deltas.
const spec = [proposal, ...Object.values(deltas)].join('\n');
const packages = JSON.parse(read0('work-packages.json'));

let failed = 0;
function check(id, text, ok, detail) {
  if (ok) console.log(`PASS ${id} ${text}`);
  else { failed++; console.log(`FAIL ${id} ${text}${detail ? ' :: ' + detail : ''}`); }
}
const same = (a, b) => JSON.stringify(a) === JSON.stringify(b);

function script(id) {
  const m = html.match(new RegExp(`<script id="${id}">([\\s\\S]*?)</script>`));
  if (!m) throw new Error(`Skript ${id} fehlt in mockup.html`);
  return m[1];
}

// Ohne window und document: scheitert, sobald Modell oder Ansicht den DOM brauchen.
const ctx = vm.createContext({ console });
vm.runInContext(script('rights-model'), ctx, { filename: 'rights-model' });
vm.runInContext(script('rights-view'), ctx, { filename: 'rights-view' });
const M = ctx.CTMRights;
const V = ctx.CTMRightsView;
check('AC7', 'Modell und Ansicht laufen ohne Browser', !!M && !!V);

const ids = M.CATALOG.map(r => r.id);
const label = id => M.labelOf(id);
const groupLabel = g => M.GROUPS.find(x => x.id === g).label;
const render = (state, ui, hash) => V.page({ state, ui: { actor: 'a1', account: 'a1', tour: 'c1', query: '', request: 0, ...ui }, route: V.resolveRoute(hash) });

// Tabellen aus Vorschlag und Spezifikationen: Zeilen nach einer Kopfzeile, bis zur ersten Nicht-Tabellenzeile.
function table(header) {
  const lines = spec.split('\n');
  const start = lines.findIndex(l => l.trim() === header);
  if (start < 0) return null;
  const rows = [];
  for (let i = start + 2; i < lines.length && lines[i].startsWith('|'); i++) {
    rows.push(lines[i].slice(1, -1).split('|').map(c => c.trim()));
  }
  return rows;
}

// Synthetische Bestände der Szenarien.
const fresh = () => M.seed();
function addRole(s, id, name, grants) { s.roles.push({ id, name, grants }); return s.roles[s.roles.length - 1]; }
function addAccount(s, id, email, roles, tours, extra) {
  const a = { id, email, roles, tours: tours || [], confirmed: true, hasPassword: true, locked: false, ...(extra || {}) };
  s.accounts.push(a);
  return a;
}
// theke@: Erfassung und Kasse teilen „Abholungen suchen und lesen“.
function thekeState() {
  const s = fresh();
  addRole(s, 'r-erf', 'Erfassung', { 'abholungen.erfassen': 'alle', 'abholungen.lesen': 'alle' });
  addRole(s, 'r-kasse', 'Kasse', { 'abholungen.lesen': 'alle', 'geld.kennzahlen': 'alle' });
  addAccount(s, 'a8', 'theke@beispiel.de', ['r-erf', 'r-kasse']);
  return s;
}
function withdraw(s, roleId, rightId) { const d = M.openEditor(s, roleId); M.toggle(d, rightId, false); return M.saveRoleRights(s, 'a1', d); }
// verwalter@ mit Kontenpflege und Tourteam (Tour Nord), helfer@ mit Tourteam ohne Tour.
function verwalterState() {
  const s = fresh();
  addRole(s, 'r-pflege', 'Kontenpflege', { 'verwaltung.konten': 'alle' });
  addAccount(s, 'a9', 'verwalter@beispiel.de', ['r-pflege', 'r-tourteam'], ['c1']);
  addAccount(s, 'a10', 'helfer@beispiel.de', ['r-tourteam'], []);
  return s;
}
// orga@ einziges nutzbares Verwaltungskonto; alt@ gesperrt; SuperUser in Orga.
function lastAdminState(locked) {
  const s = fresh();
  addRole(s, 'r-pflege', 'Kontenpflege', { 'verwaltung.konten': 'alle' });
  addAccount(s, 'a11', 'alt@beispiel.de', ['r-pflege'], [], { locked });
  addAccount(s, 'su', 'SuperUser', ['r-orga']);
  M.account(s, 'a5').roles = ['r-annahme'];
  return s;
}
function stammState() {
  const s = fresh();
  addRole(s, 'r-st', 'Stammdaten', { 'strassen.lesen': 'alle', 'strassen.pflegen': 'alle' });
  addAccount(s, 'a12', 'stamm@beispiel.de', ['r-st']);
  return s;
}
const totals = st => [st.pickups.length, st.pickups.reduce((n, p) => n + p.trees, 0), st.pickups.reduce((n, p) => n + p.amount, 0)];
const missingIncomplete = { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Orga', Tourteam: 'Tourteam' } };

// ---------- AC5: Rechtekatalog ----------
{
  check('AC5', 'Kennungen sind eindeutig und folgen dem Muster bereich.aktion',
    new Set(ids).size === ids.length && ids.every(id => /^[a-z]+\.[a-z]+$/.test(id)) && ids.length === 17, ids.join(','));
  check('AC5', 'Jede Kennung beginnt mit ihrem Funktionsbereich, jeder Bereich hat Rechte',
    M.CATALOG.every(r => r.id.split('.')[0] === r.group) && M.GROUPS.every(g => M.CATALOG.some(r => r.group === g.id)));
  check('AC5', 'Erfassung, Lesen, Ändern, Löschen, Exporte, Geld, Touren, Verteilung, Straßen, Annahmestellen und Verwaltung sind abgedeckt',
    ['abholungen.erfassen', 'abholungen.lesen', 'abholungen.aendern', 'abholungen.loeschen', 'abholungen.exportieren', 'geld.kennzahlen',
      'sammlung.lesen', 'sammlung.exportieren', 'zettel.lesen', 'strassen.pflegen', 'annahmestellen.pflegen', 'verwaltung.konten'].every(id => ids.includes(id)));
  check('AC5', 'Jedes Recht hat Bezeichnung und Wirkung, Voraussetzungen verweisen auf Rechte desselben Bereichs',
    M.CATALOG.every(r => r.label && r.effect.length > 20 && r.needs.every(n => ids.includes(n) && n.split('.')[0] === r.group)));
  check('AC5', 'Nur die Verwaltung ist privilegiert', M.CATALOG.filter(r => r.privileged).map(r => r.id).join() === 'verwaltung.konten');

  const rows = table('| Kennung | Bezeichnung | Bereich | Wirkung |');
  check('AC5', 'Die Spezifikation rollenrechte enthält den Rechtekatalog als Tabelle', !!rows && rows.length === 17, rows && rows.length);
  if (rows) {
    const specCatalog = rows.map(r => ({ id: r[0].replace(/`/g, ''), label: r[1], group: r[2], effect: r[3] }));
    const mockCatalog = M.CATALOG.map(r => ({ id: r.id, label: r.label, group: groupLabel(r.group), effect: r.effect }));
    const diff = specCatalog.filter((r, i) => !same(r, mockCatalog[i]));
    check('AC5', 'Kennung, Bezeichnung, Bereich und Wirkung in Spezifikation und Entwurf stimmen wörtlich überein, in derselben Reihenfolge',
      diff.length === 0, JSON.stringify(diff[0]));
  }
  check('AC5', 'Die drei Profilaktionen stehen mit Kennung in der Spezifikation',
    M.PROFILE_RIGHTS.every(r => spec.includes(`${r.label} (\`${r.id}\`)`)), M.PROFILE_RIGHTS.map(r => r.id).join());
  check('AC5', 'Die Profilseite bleibt, wie sie ist; keine neue Profilansicht in Spezifikation und Paket',
    spec.includes('Die Profilseite bleibt, wie sie ist.') && /neue Profilansicht/.test(packages[0].description) && !/Profil mit eigenen Rollen/.test(spec + JSON.stringify(packages)));
  check('AC5', 'Eigenes Konto: festgelegte Antwortfelder in Spezifikation und Entwurf',
    same(M.OWN_ACCOUNT_FIELDS, ['Id', 'UserName', 'Email', 'EmailConfirmed', 'Roles']) &&
    spec.includes('Die Antwort enthält nur Id, UserName, Email, EmailConfirmed und die Rollen mit Id und Name.'));
  check('AC5', 'proposal.md begründet die Bündelungen', /^### Warum Rechte gebündelt sind$/m.test(proposal) && ['Lesen mit Ausgabe', 'Pflegen', 'Abholungen und Sammlung', 'Verwaltung'].every(b => spec.includes(`**${b}**`)));
}

// ---------- AC6: Startbelegung ----------
{
  const rows = table('| Recht | Orga | Annahme | Tourteam | Ohne Rolle, neue Rolle |');
  const matrix = M.matrix();
  check('AC6', 'Die Spezifikation enthält die Startbelegung mit allen 17 Rechten und vier Spalten', !!rows && rows.length === 17 && rows.every(r => r.length === 5));
  if (rows) {
    const diff = rows.filter((r, i) => !(r[0] === matrix[i].label && same(r.slice(1), matrix[i].cells)));
    check('AC6', 'Jede Zelle der Startbelegung stimmt zwischen Spezifikation und Entwurf überein', diff.length === 0, JSON.stringify(diff[0]));
  }
  check('AC6', 'Jede Zelle entscheidet: Ja, Alle Touren, Zugeordnete Touren oder —',
    matrix.every(r => r.cells.every(c => ['Ja', 'Alle Touren', 'Zugeordnete Touren', '—'].includes(c))));
  check('AC6', 'Umfang steht nur bei Rechten mit wählbarem Umfang',
    matrix.every(r => r.cells.every(c => !/Touren/.test(c) || M.rightById(r.id).scoped)));
  const [orga, annahme, tourteam] = M.TEMPLATES.map(t => Object.keys(t.grants).length);
  check('AC6', 'Orga hat 17, Annahme 3, Tourteam 2 Rechte, neue Rollen keines', orga === 17 && annahme === 3 && tourteam === 2);
  check('AC6', 'Annahme: erfassen, suchen und lesen, korrigieren; nicht löschen, keine Dateien, keine Summen',
    same(Object.keys(M.TEMPLATES[1].grants), ['abholungen.erfassen', 'abholungen.lesen', 'abholungen.aendern']));
  check('AC6', 'Tourteam: nur zugeordnete Touren lesen und als PDF, keine CSV oder Excel',
    same(M.TEMPLATES[2].grants, { 'sammlung.lesen': 'zugeordnet', 'sammlung.ausdruck': 'zugeordnet' }));
  check('AC6', 'Die Vorlagen halten die Voraussetzungen des Editors ein',
    M.TEMPLATES.every(t => Object.keys(t.grants).every(id => M.rightById(id).needs.every(n => t.grants[n]))));

  const s = fresh();
  const st = M.createRole(s, 'a1', 'Neue Rolle');
  check('AC6', 'Eine neu angelegte Rolle hat kein Recht', st.ok && M.rightCount(st.role) === 0 && st.message === 'Rolle angelegt: Neue Rolle.');
  const col = { 'r-orga': 0, 'r-annahme': 1, 'r-tourteam': 2 };
  const bad = [];
  s.accounts.forEach(a => ids.forEach(id => {
    const expected = a.roles.some(r => matrix.find(m => m.id === id).cells[col[r]] !== '—');
    const got = !!M.effective(s, a.id)[id];
    if (expected !== got) bad.push(`${a.email} ${id}`);
  }));
  check('AC6', 'Jedes synthetische Konto hat genau die Rechte seiner Rollen laut Startbelegung', bad.length === 0, bad.join('; '));
  check('AC6', 'Das Konto ohne Rolle hat kein Fachrecht, aber die Profilaktionen',
    Object.keys(M.effective(s, 'a7')).length === 0 && M.PROFILE_RIGHTS.every(r => M.can(s, 'a7', r.id).ok));
  addAccount(s, 'su', 'SuperUser', ['r-orga']);
  check('AC6', 'SuperUser hat auch mit der Rolle Orga kein Fachrecht und gilt nicht als nutzbar',
    Object.keys(M.effective(s, 'su')).length === 0 && !M.usable(M.account(s, 'su')) && same(M.menuFor(s, 'su'), ['Profil', 'Abmelden']));
}

// ---------- AC1: Rechte einer Rolle bearbeiten ----------
{
  const s = fresh();
  const d = M.openEditor(s, 'r-annahme');
  check('AC1', 'Die Beispielrolle Annahme öffnet mit ihren drei gespeicherten Rechten',
    same(Object.keys(d.grants).sort(), ['abholungen.aendern', 'abholungen.erfassen', 'abholungen.lesen']));
  const page = render(s, { draft: d }, '#/rollen/r-annahme');
  const boxes = page.match(/<input type="checkbox"/g) || [];
  const labels = ids.filter(id => page.includes(`<label for="r-${id}">`) && page.includes(`id="r-${id}"`));
  check('AC1', 'Die Rechteseite zeigt sieben Gruppen mit je einer Beschriftung und allen 17 Rechten mit Kennung und Wirkung',
    (page.match(/<fieldset class="group"/g) || []).length === 7 && boxes.length === 17 && labels.length === 17 &&
    M.CATALOG.every(r => page.includes(r.effect.replace(/&/g, '&amp;')) && page.includes(`<code>${r.id}</code>`)));
  check('AC1', 'Die Rechteseite nennt die Konten der Rolle und hat Speichern und Abbrechen',
    page.includes('Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de.') &&
    page.includes('id="save-rights">Speichern</button>') && page.includes('id="cancel-rights" data-action="cancel">Abbrechen</button>'));
  check('AC1', 'Das gebrauchte Leserecht ist gesperrt und erklärt',
    /id="r-abholungen\.lesen" data-right="abholungen\.lesen" checked disabled aria-describedby="hint-abholungen\.lesen"/.test(page) &&
    page.includes('Wird für „Abholungen korrigieren“ gebraucht.'));
  check('AC1', 'Das Verwaltungsrecht ist als privilegiert markiert', /r-verwaltung\.konten">.*?<span class="badge">privilegiert<\/span>/.test(page));

  // Abbrechen: Haken setzen, nicht speichern.
  M.toggle(d, 'abholungen.loeschen', true);
  check('AC1', 'Abbrechen verwirft: Annahme bleibt im Speicher bei drei Rechten, erneutes Öffnen zeigt drei Haken',
    M.rightCount(M.role(s, 'r-annahme')) === 3 && Object.keys(M.openEditor(s, 'r-annahme').grants).length === 3 &&
    /<tr data-role="r-annahme"><td>Annahme<\/td><td class="num">3<\/td><td class="num" data-cell="count">3<\/td>/.test(render(s, {}, '#/rollen')));
  const saved = M.saveRoleRights(s, 'a1', d);
  check('AC1', 'Haken bei „Abholungen löschen“ und Speichern meldet „Rechte gespeichert: Annahme, 4 Rechte.“',
    saved.ok && saved.message === 'Rechte gespeichert: Annahme, 4 Rechte.', saved.message || JSON.stringify(saved.errors));
  check('AC1', 'Erneutes Öffnen zeigt dieselbe Auswahl mit vier Haken',
    same(Object.keys(M.openEditor(s, 'r-annahme').grants).sort(), ['abholungen.aendern', 'abholungen.erfassen', 'abholungen.lesen', 'abholungen.loeschen']));
  const list = render(s, { message: saved.message }, '#/rollen');
  check('AC1', 'Die Rollenliste zeigt die Meldung und bei Annahme 4 Rechte',
    list.includes('role="status" id="status">Rechte gespeichert: Annahme, 4 Rechte.</p>') &&
    /<tr data-role="r-annahme"><td>Annahme<\/td><td class="num">3<\/td><td class="num" data-cell="count">4<\/td>/.test(list));
  check('AC1', 'Die Rollenseite ersetzt den Hinweis zur Gleichbehandlung',
    list.includes('Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.') &&
    spec.includes('„Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.“'));

  // Neue Rolle Auswertung: ein Haken setzt das gebrauchte Leserecht mit.
  const aus = M.createRole(s, 'a1', 'Auswertung').role;
  const pageNew = render(s, { draft: M.openEditor(s, aus.id) }, '#/rollen/' + aus.id);
  check('AC1', 'Die Rechteseite einer neuen Rolle hat keinen Haken und sagt, dass Konten nur ihr Profil sehen',
    !/ checked/.test(pageNew.split('<aside')[0].replace(/name="scope"[^>]*checked/g, '')) && pageNew.includes('Noch kein Fachrecht. Konten sehen nur ihr Profil.'));
  const a = M.openEditor(s, aus.id);
  M.toggle(a, 'abholungen.exportieren', true);
  const savedA = M.saveRoleRights(s, 'a1', a);
  const reopened = M.openEditor(s, aus.id);
  check('AC1', 'Auswertung: „Abholungen als Datei ausgeben“ setzt „Abholungen suchen und lesen“ mit und sperrt es',
    savedA.ok && savedA.message === 'Rechte gespeichert: Auswertung, 2 Rechte.' && same(Object.keys(reopened.grants).sort(), ['abholungen.exportieren', 'abholungen.lesen']) &&
    M.lockReason(reopened, 'abholungen.lesen') === 'Wird für „Abholungen als Datei ausgeben“ gebraucht.', savedA.message);

  // Zweite Rolle: Tourteam mit Umfang.
  const t = M.openEditor(s, 'r-tourteam');
  check('AC1', 'Zweite Rolle Tourteam öffnet mit Umfang „Zugeordnete Touren“', t.scope === 'zugeordnet' && Object.keys(t.grants).length === 2);
  check('AC1', '„Sammeltouren pflegen“ ist beim Umfang „Zugeordnete Touren“ gesperrt', !M.toggle(t, 'sammlung.pflegen', true) && !t.grants['sammlung.pflegen'] &&
    M.lockReason(t, 'sammlung.pflegen') === 'Nur mit dem Umfang „Alle Touren“.');
  check('AC1', '„Sammeltouren lesen“ lässt sich nicht entfernen, solange der Ausdruck gesetzt ist', !M.toggle(t, 'sammlung.lesen', false) && !!t.grants['sammlung.lesen']);
  M.setScope(t, 'alle');
  M.toggle(t, 'sammlung.exportieren', true);
  check('AC1', 'Umfang „Alle Touren“ gilt für alle gesetzten Sammlungsrechte der Rolle',
    t.grants['sammlung.lesen'] === 'alle' && t.grants['sammlung.ausdruck'] === 'alle' && t.grants['sammlung.exportieren'] === 'alle');
  check('AC1', 'Ohne Speichern bleibt Tourteam bei zwei Rechten mit zugeordneten Touren',
    same(M.role(s, 'r-tourteam').grants, { 'sammlung.lesen': 'zugeordnet', 'sammlung.ausdruck': 'zugeordnet' }) && M.openEditor(s, 'r-tourteam').scope === 'zugeordnet');
}

// ---------- AC2: Summe, Umfang, Entzug ----------
{
  const s = fresh();
  check('AC2', 'Mehrfachrolle: springer@ (Annahme, Tourteam, Tour Süd) erfasst und öffnet Tour Süd, nicht Tour Nord',
    M.can(s, 'a6', 'abholungen.erfassen').ok && M.can(s, 'a6', 'sammlung.lesen', 'c2').ok && !M.can(s, 'a6', 'sammlung.lesen', 'c1').ok);
  check('AC2', 'Ohne passendes Recht gesperrt: springer@ darf keine Abholungen löschen',
    M.can(s, 'a6', 'abholungen.loeschen').reason === 'Ihrem Konto fehlt das Recht „Abholungen löschen“.');
  check('AC2', 'Größerer Umfang gewinnt: leitung@ mit Orga und Annahme liest alle Touren',
    M.effective(s, 'a5')['sammlung.lesen'].scope === 'alle' && same(M.effective(s, 'a5')['abholungen.lesen'].via, ['Orga', 'Annahme']));
  const lost = M.saveAccount(s, 'a1', 'a5', { roles: ['r-annahme'], tours: [] });
  check('AC2', 'leitung@ verliert die Rolle Orga: Suche bleibt über Annahme, Abholungsexport und Benutzer liefern 403',
    lost.ok && M.searchPickups(s, 'a5', 'Ahorn').rows.length === 1 && M.request(s, 'a5', 'GET', '/export/registrations/csv').status === 403 &&
    M.request(s, 'a5', 'GET', '/application-users').status === 403, JSON.stringify(lost));

  // Gemeinsames Recht aus zwei Rollen: erster und letzter Entzug bei derselben Anmeldung.
  const k = thekeState();
  check('AC2', 'theke@ sucht vor dem Entzug über beide Rollen', same(M.effective(k, 'a8')['abholungen.lesen'].via, ['Erfassung', 'Kasse']));
  const first = withdraw(k, 'r-erf', 'abholungen.lesen');
  check('AC2', 'Erster Entzug: Suche nach „Ahorn“ findet Anna Ahorn über Kasse, Erfassen und Einnahmen bleiben',
    first.ok && same(M.searchPickups(k, 'a8', 'Ahorn').rows.map(r => r.name), ['Anna Ahorn']) && M.can(k, 'a8', 'abholungen.erfassen').ok &&
    M.startView(k, 'a8').sections.includes('Einnahmen') && M.startView(k, 'a8').sections.includes('Spenden'));
  const draftOnly = M.openEditor(k, 'r-kasse');
  M.toggle(draftOnly, 'abholungen.lesen', false);
  check('AC2', 'Ein nicht gespeicherter Entzug wirkt nicht', M.searchPickups(k, 'a8', 'Ahorn').ok);
  const last = M.saveRoleRights(k, 'a1', draftOnly);
  const search = M.searchPickups(k, 'a8', 'Ahorn');
  check('AC2', 'Letzter Entzug: die nächste Suche zeigt „Kein Zugriff“ und keine Zeile',
    last.ok && !search.ok && search.rows.length === 0 &&
    search.message === 'Kein Zugriff. Ihrem Konto fehlt das Recht „Abholungen suchen und lesen“. Bitte wenden Sie sich an die Orga.', search.message);
  check('AC2', 'Letzter Entzug: direkter Aufruf der Seite mit bisheriger Anmeldung liefert 403', M.request(k, 'a8', 'GET', '/registrations').status === 403);
  const pick = M.savePickup(k, 'a8', { name: 'Clara Ceder', street: 'Ahornweg', house: 7, trees: 1, amount: 10 });
  check('AC2', 'Letzter Entzug: Erfassen gelingt weiter, das Formular bleibt offen, ohne Verweis auf die Tour',
    pick.ok && pick.stay && pick.link === null && pick.message === 'Abholung gespeichert: Clara Ceder, Ahornweg 7. Sie steht auf Tour Nord.', pick.message);
  check('AC2', 'Letzter Entzug: Einnahmen und Spenden bleiben auf Start', same(M.startView(k, 'a8').sections, ['Einnahmen', 'Spenden']));
  check('AC2', 'Mit Leserecht führt Speichern wie heute zur Liste, mit Tourrecht samt Verweis',
    (r => r.ok && !r.stay && r.link === 'Tour Nord öffnen')(M.savePickup(fresh(), 'a1', { name: 'Dora Douglasie', street: 'Ahornweg', house: 9 })));

  // Entzug eines Rechts bei offener Tour.
  const s2 = fresh();
  const before = M.tourDetail(s2, 'a3', 'c1', '');
  const d = M.openEditor(s2, 'r-tourteam');
  M.toggle(d, 'sammlung.ausdruck', false);
  M.toggle(d, 'sammlung.lesen', false);
  const saved = M.saveRoleRights(s2, 'a1', d);
  const after = M.tourDetail(s2, 'a3', 'c1', 'Ahorn');
  check('AC2', 'Tourteam verliert „Sammeltouren lesen“: die nächste Suche in der offenen Tour zeigt „Kein Zugriff“ und keine Zeile, das PDF liefert 403',
    before.ok && before.rows.length === 2 && saved.ok && !after.ok && after.rows.length === 0 &&
    after.message === 'Kein Zugriff. Ihrem Konto fehlt das Recht „Sammeltouren lesen“. Bitte wenden Sie sich an die Orga.' &&
    M.request(s2, 'a3', 'GET', '/export/collectiontours/c1/registrations/pdf').status === 403, after.message);
  check('AC2', 'Die Wirkungsansicht zeigt den gespeicherten Stand: Tour Nord für team-nord@ gesperrt',
    /<tr data-right="sammlung\.lesen"><td>Tour Nord öffnen<\/td>.*?<span class="no">Gesperrt<\/span>/.test(render(s2, { account: 'a3' }, '#/wirkung')));
  check('AC2', 'Die Spezifikation beschreibt die Zeitgrenze als neue Prüfung des jeweiligen Rechts mit Beispielen',
    ['Zeitgrenze: Jede Fachaktion prüft ihr Recht neu', 'Eine weiterhin erlaubte Aktion gelingt weiter.', 'weiter gültigem Cookie', 'verliert die Rolle Orga', 'Erfassung verliert', 'Kasse verliert', 'Tour Nord offen']
      .every(x => spec.includes(x)));
}

// ---------- AC3: Oberfläche, Server, Felder ----------
{
  const s = fresh();
  const nord = M.tourDetail(s, 'a3', 'c1', '');
  check('AC3', 'Tourteam sieht in der eigenen Tour den Kopf und Adresse, Name, Bäume, Kommentar, Telefon, keine E-Mail, kein „Team bearbeiten“',
    same(nord.fields, ['Adresse', 'Name', 'Bäume', 'Kommentar', 'Telefon']) && nord.rows.every(r => !('mail' in r) && !('amount' in r)) &&
    same(nord.rows.map(r => r.name), ['Anna Ahorn', 'Erik Eiche']) && nord.header.some(h => h[1] === 'Pritsche 1') && !nord.editTeam && M.tourDetail(s, 'a1', 'c1', '').editTeam);
  check('AC3', 'Die Suche nach einer E-Mail findet für das Tourteam nichts, für die Orga einen Treffer',
    M.tourDetail(s, 'a3', 'c1', 'anna@beispiel.de').rows.length === 0 && M.tourDetail(s, 'a1', 'c1', 'anna@beispiel.de').rows.length === 1);
  check('AC3', 'Tourkarten auf Start: team-nord@ nur Tour Nord, orga@ beide, annahme@ keine',
    same(M.tourCards(s, 'a3'), ['Tour Nord']) && same(M.tourCards(s, 'a1'), ['Tour Nord', 'Tour Süd']) && M.tourCards(s, 'a2').length === 0);
  check('AC3', 'Die Ausgabe bietet team-nord@ nur PDF, der Orga alle drei Formate', same(M.exportFormats(s, 'a3', 'c1'), ['pdf']) && same(M.exportFormats(s, 'a1', 'c1'), ['csv', 'excel', 'pdf']));
  const pdf = M.tourOutput(s, 'a3', 'c1', 'pdf', false);
  const pre = M.tourOutput(s, 'a3', 'c1', 'pdf', true);
  check('AC3', 'PDF der eigenen Tour: Kopf, Adresse, Name, Bäume, Kommentar und Summe, ohne Telefon, E-Mail und Betrag',
    pdf.status === 200 && same(pdf.columns, ['Adresse', 'Name', 'Bäume', 'Kommentar']) && pdf.total === 'Summe Bäume: 3' &&
    same(pdf.header.map(h => h[0]), ['Sammeltour', 'Fahrzeug', 'Fahrer', 'Teamleiter', 'Team', 'Anzahl']) &&
    !/@|0151|Betrag/.test(JSON.stringify(pdf)));
  // Vorschau und Datei: gleiche Felder für jedes Konto, jede Tour und jedes Format.
  const sx = fresh();
  addRole(sx, 'r-x', 'Fahrdienst', { 'sammlung.lesen': 'zugeordnet', 'sammlung.exportieren': 'zugeordnet' });
  addAccount(sx, 'a13', 'fahrdienst@beispiel.de', ['r-x'], ['c1']);
  const diffs = [];
  sx.accounts.forEach(a => sx.tours.forEach(t => ['csv', 'excel', 'pdf'].forEach(f => {
    const file = M.tourOutput(sx, a.id, t.id, f, false);
    const p = M.tourOutput(sx, a.id, t.id, f, true);
    if (file.status !== p.status || !same(file.columns, p.columns) || !same(file.header, p.header) || file.total !== p.total ||
      !same(p.rows, file.rows.slice(0, 3))) diffs.push(`${a.email} ${t.id} ${f}`);
  })));
  check('AC3', 'Vorschau und Datei zeigen für jedes Konto, jede Tour und jedes Format dieselben Felder', diffs.length === 0 && pre.rows.length === 2, diffs.join('; '));
  check('AC3', 'CSV einer zugeordneten Tour ohne Mail, bei allen Touren mit Mail',
    same(M.tourOutput(sx, 'a13', 'c1', 'csv').columns, ['Id', 'Address', 'Customer', 'TreeCount', 'Comment', 'Phone']) &&
    same(M.tourOutput(sx, 'a1', 'c1', 'csv').columns, ['Id', 'Address', 'Customer', 'TreeCount', 'Comment', 'Phone', 'Mail']));
  check('AC3', 'CSV und Excel der eigenen Tour und das PDF der fremden Tour liefern team-nord@ 403 ohne Inhalt',
    ['csv', 'excel'].every(f => M.tourOutput(s, 'a3', 'c1', f).status === 403 && M.tourOutput(s, 'a3', 'c1', f).rows.length === 0) &&
    M.tourOutput(s, 'a3', 'c2', 'pdf').status === 403);
  const pdfPath = '/export/collectiontours/c1/registrations/pdf';
  check('AC3', 'Filter auf ein Feld, das die Ausgabe nicht enthält, antwortet 400: Mail, Phone und Donation im PDF',
    ['Mail ne null', 'Phone ne null', 'Donation gt 0'].every(f => M.request(s, 'a3', 'GET', `${pdfPath}?$filter=${f}`).status === 400) &&
    M.request(s, 'a1', 'GET', `${pdfPath}?$filter=Mail ne null`).status === 400 &&
    M.request(s, 'a3', 'GET', `${pdfPath}?$filter=Customer eq 'Anna Ahorn'`).status === 200 &&
    M.request(sx, 'a13', 'GET', '/export/collectiontours/c1/registrations/csv?$orderby=Mail').status === 400 &&
    M.request(sx, 'a1', 'GET', '/export/collectiontours/c1/registrations/csv?$orderby=Mail').status === 200);
  check('AC3', 'Adressvarianten mit Dateinamen folgen derselben Regel',
    M.request(s, 'a3', 'GET', "/export/registrations/excel(fileName='Liste')").status === 403 &&
    M.request(s, 'a3', 'GET', "/export/streets/csv(fileName='Strassen')").status === 403 &&
    M.request(s, 'a3', 'GET', "/export/collectiontours/c1/registrations/pdf(fileName='Nord')").status === 200 &&
    M.request(s, 'a1', 'GET', "/export/registrations/csv(fileName='Liste')?$filter=Donation gt 0").status === 200);
  check('AC3', 'Technische Adressen bleiben und brauchen Anmeldung und Verwaltungsrecht',
    ['/ssrsproxy/http/host/80/ReportServer', '/upload/image', '/upload/single'].every(p =>
      M.request(s, 'a1', 'POST', p).status === 200 && M.request(s, 'a3', 'POST', p).status === 403 && M.request(s, null, 'POST', p).status === 401) &&
    M.request(s, 'a2', 'GET', '/__ssrsreport').status === 403 && M.ROUTES.every(r => r.mode !== 'entfaellt'));
  check('AC3', 'Technische Adressen sind vor dem Einschalten für jedes Konto gesperrt, ohne Anmeldung 401',
    ['/ssrsproxy/http/host/80/ReportServer', '/upload/image', '/upload/single'].every(p =>
      ['a1', 'a2'].every(a => M.request(M.legacyStore(), a, 'POST', p).status === 403) && M.request(M.legacyStore(), null, 'POST', p).status === 401) &&
    M.request(M.legacyStore(), 'a1', 'GET', '/__ssrsreport').status === 403 &&
    spec.includes('Vor dem Einschalten und nach einem Abbruch hat niemand dieses Recht; dann antworten sie jedem Konto 403.'));
  check('AC3', 'Benutzerliste: nur mit Verwaltungsrecht, nur festgelegte Felder, weitere Felder 400; eigenes Konto ändern 403',
    M.request(s, 'a1', 'GET', '/odata/Identity/ApplicationUsers?$expand=Roles').status === 200 &&
    ['SecurityStamp', 'PasswordHash'].every(f => M.request(s, 'a1', 'GET', `/odata/Identity/ApplicationUsers?$select=${f}`).status === 400) &&
    M.request(s, 'a2', 'GET', '/odata/Identity/ApplicationUsers').status === 403 &&
    ["PATCH /odata/Identity/ApplicationUsers('a1')", 'PATCH /odata/Identity/ApplicationUsers/a1', "DELETE /odata/Identity/ApplicationUsers('a1')"].every(x => {
      const [m, p] = x.split(' '); const r = M.request(s, 'a1', m, p); return r.status === 403 && r.text === M.OWN_ACCOUNT;
    }) && M.request(s, 'a1', 'PATCH', "/odata/Identity/ApplicationUsers('a7')").status === 200 &&
    spec.includes('Das gilt für die Liste und für die Schreibweise mit Klammern und mit Schrägstrich gleich.'));
  check('AC3', 'Dateien verlangen immer eine Anmeldung, auch vor dem Einschalten',
    M.ROUTES.filter(r => r.path.startsWith('/export/')).every(r => M.request(M.legacyStore(), null, 'GET', r.path.replace(/\{[^}]+\}/g, 'c1')).status === 401) &&
    M.request(M.legacyStore(), 'a2', 'GET', '/export/registrations/csv').status === 200);
  const own = M.request(s, 'a7', 'GET', "/odata/Identity/ApplicationUsers('a7')?$expand=Roles");
  check('AC3', 'Eigenes Konto über die Klammeradresse mit $expand=Roles: 200 mit den festgelegten Feldern; fremdes 403; weitere Felder 400',
    own.status === 200 && same(own.fields, M.OWN_ACCOUNT_FIELDS) &&
    M.request(s, 'a7', 'GET', '/odata/Identity/ApplicationUsers/a7').status === 200 &&
    M.request(s, 'a7', 'GET', "/odata/Identity/ApplicationUsers('a1')").status === 403 &&
    M.request(s, 'a7', 'GET', "/odata/Identity/ApplicationUsers('a7')?$select=SecurityStamp").status === 400 &&
    M.request(s, 'a1', 'GET', "/odata/Identity/ApplicationUsers('a7')?$expand=Roles").status === 200 &&
    M.request(s, 'a1', 'GET', "/odata/Identity/ApplicationUsers('a7')?$select=PasswordHash").status === 400 &&
    M.request(s, 'a2', 'PATCH', "/odata/Identity/ApplicationUsers('a7')").status === 403);
  check('AC3', 'Ohne Anmeldung liefert eine geschützte Adresse 401', M.request(s, null, 'GET', '/export/registrations/csv').status === 401);

  const del = M.deletePickup(s, 'a2', 'p1');
  check('AC3', 'Annahme löscht direkt im Fachdienst: abgelehnt, weiter 4 Abholungen mit 6 Bäumen und 58 Euro',
    !del.ok && del.message.includes('Ihrem Konto fehlt das Recht „Abholungen löschen“.') && same(totals(s), [4, 6, 58]), JSON.stringify(totals(s)));
  const st = stammState();
  const street = M.deleteStreet(st, 'a12', 's1');
  check('AC3', 'Straße mit Abholung ohne „Abholungen löschen“: Meldung ohne Namen, Straße und Abholungen bleiben',
    !street.ok && street.message === 'Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.' &&
    st.streets.some(x => x.id === 's1') && same(totals(st), [4, 6, 58]) && !street.message.includes('Anna'), street.message);
  check('AC3', 'Straße ohne Abholungen löscht das Pflegerecht allein', M.deleteStreet(st, 'a12', 's5').ok && !st.streets.some(x => x.id === 's5'));
  check('AC3', 'Jedes Inventar-Recht steht im Katalog oder ist eine Profilaktion oder ein fester Modus',
    M.ROUTES.every(r => ['angemeldet', 'offen', 'eigenes'].includes(r.mode) || M.rightById(r.mode)) &&
    M.SERVICE.every(x => x.rights.every(r => r === 'technisch' || ids.includes(r))));
  check('AC3', 'Tourdetail und Ausgabe lesen den Tourkopf mit „Sammeltouren lesen“, nicht nur mit dem Pflegerecht',
    same(M.SERVICE.find(x => x.name === 'GetCollectionTourById').rights, ['sammlung.lesen']) &&
    M.SERVICE.find(x => x.name === 'GetPickupRowById').rights.includes('abholungen.erfassen'));
  check('AC3', 'Jedes Recht des Katalogs schützt mindestens eine Seite, Adresse oder Fachdienstmethode',
    ids.every(id => id === 'geld.kennzahlen' ? M.SERVICE.some(x => x.rights.includes(id)) : M.ROUTES.some(r => r.mode === id) || M.SERVICE.some(x => x.rights.includes(id))));
  check('AC3', 'Jedes Recht hat eine Aktion in der Wirkungsansicht', ids.every(id => M.ACTIONS.some(a => a.right === id)));

  // Unabhängiger Abgleich des Inventars mit dem Quelltext.
  const src = join(root, 'src', 'ChristmasTreeManager');
  if (!existsSync(src)) {
    console.log('SKIP AC3 Quelltext unter src/ nicht gefunden; Inventarabgleich nicht ausgeführt');
  } else {
    const read = f => readFileSync(f, 'utf8').replace(/\r\n?/g, '\n');
    const pagesDir = join(src, 'Components', 'Pages');
    const pages = readdirSync(pagesDir).filter(f => f.endsWith('.razor'))
      .flatMap(f => [...read(join(pagesDir, f)).matchAll(/@page "([^"]+)"/g)].map(m => `SEITE ${m[1]}`));
    const routes = [];
    const ctrlDir = join(src, 'Controllers');
    readdirSync(ctrlDir).filter(f => f.endsWith('.cs')).forEach(f => {
      const text = read(join(ctrlDir, f));
      const prefix = (text.match(/^\[Route\("([^"]+)"\)\]\s*\npublic/m) || [])[1] || '';
      let attrs = [];
      text.split('\n').forEach(line => {
        const l = line.trim();
        const a = l.match(/^\[(HttpGet|HttpPost|HttpPatch|HttpDelete|Route)(?:\("([^"]*)"\))?\]$/);
        if (a) { attrs.push(a); return; }
        if (l.startsWith('[')) return;
        const m = l.match(/^public\s+(?!partial|class)[\w<>?,\s]+?\s+(\w+)\s*\(/);
        if (m && !/^public\s+(partial\s+)?class/.test(l)) {
          const name = m[1];
          const list = attrs.length ? attrs : [[null, 'ANY', undefined]];
          list.forEach(a => {
            const method = a[1] === 'Route' || a[1] === 'ANY' ? 'ANY' : a[1].replace('Http', '').toUpperCase();
            let path = a[2] === undefined ? '' : a[2];
            if (!path.startsWith('/')) path = (prefix ? prefix.replace('[action]', name) + (path ? '/' + path : '') : path);
            path = ('/' + path.replace(/^\//, '')).replace(/\(fileName='\{fileName\}'\)/, '');
            routes.push(`${method} ${path}`);
          });
        }
        if (!l.startsWith('[')) attrs = [];
      });
    });
    // Adressen, die die App selbst an die Identity-Schnittstelle schickt (Schreibweise mit Klammern).
    const security = read(join(src, 'Services', 'SecurityService.cs'));
    const odata = [];
    security.split(/\n\s*public\s/).forEach(body => {
      const u = body.match(/new Uri\(_baseIdentityUri, \$"([^"]+)"\)/);
      if (!u) return;
      const verb = /HttpMethod\.Patch/.test(body) ? 'PATCH' : /DeleteAsync/.test(body) ? 'DELETE' : /PostAsync/.test(body) ? 'POST' : /GetAsync/.test(body) ? 'GET' : null;
      if (verb) odata.push(`${verb} /odata/Identity/${u[1].split('?')[0].replace('{id}', '{Id}')}`);
    });
    const sourceRoutes = [...new Set([...pages, ...routes, ...odata])];
    const inventory = M.ROUTES.map(r => `${r.method} ${r.path}`);
    const missing = sourceRoutes.filter(r => !inventory.includes(r));
    const invented = M.ROUTES.filter(r => !r.note.startsWith('neu') && !sourceRoutes.includes(`${r.method} ${r.path}`)).map(r => `${r.method} ${r.path}`);
    check('AC3', `Die Klammeradressen aus SecurityService (${odata.length}) sind erkannt`, odata.length >= 7 && odata.includes("GET /odata/Identity/ApplicationUsers('{Id}')") && odata.includes("PATCH /odata/Identity/ApplicationUsers('{Id}')"), odata.join('; '));
    check('AC3', `Jede Seite und Adresse des Quelltexts (${sourceRoutes.length}) steht im Inventar`, missing.length === 0, missing.join('; '));
    check('AC3', 'Das Inventar nennt nur Seiten und Adressen, die es im Quelltext gibt, außer der neuen Rechteseite', invented.length === 0, invented.join('; '));
    const service = read(join(src, 'Services', 'ApplicationDbService.cs'));
    const methods = [...new Set([...service.matchAll(/^\s*public\s+(?!class)[\w<>?,\s.]+?\s+(\w+)(?:<\w+>)?\s*\(/gm)].map(m => m[1]))];
    const names = M.SERVICE.map(x => x.name);
    check('AC3', `Jede öffentliche Methode des Fachdienstes (${methods.length}) steht mit Recht im Inventar`,
      methods.length > 30 && methods.every(n => names.includes(n)) && names.every(n => methods.includes(n)),
      methods.filter(n => !names.includes(n)).concat(names.filter(n => !methods.includes(n))).join('; '));
    // Interne Aufrufe: Die äußere Methode prüft; das Tourdetail und die Ausgabe lesen den Tourkopf intern über GetCollectionTourById.
    const bodies = {};
    service.split(/\n\s*public\s/).forEach(b => { const m = b.match(/^[\w<>?,\s.]+?\s+(\w+)(?:<\w+>)?\s*\(/); if (m) bodies[m[1]] = b; });
    const callsById = ['GetCollectionTourDetail', 'GetCollectionTourExport'].every(n => /GetCollectionTourById\(/.test(bodies[n] || ''));
    check('AC3', 'Tourdetail und Ausgabe rufen GetCollectionTourById intern; die Spezifikation regelt interne Aufrufe über die äußere Methode',
      callsById && spec.includes('Ruft eine Methode intern eine andere auf, gilt die Prüfung der äußeren Methode') &&
      ['GetCollectionTourDetail', 'GetCollectionTourExport'].every(n => M.SERVICE.find(x => x.name === n).rights.every(r => [r].concat(M.rightById(r).needs).includes('sammlung.lesen'))));
  }
}

// ---------- AC4: Verwaltung, Selbstvergabe, Übergang ----------
{
  const s = fresh();
  const d = M.openEditor(s, 'r-annahme');
  M.toggle(d, 'abholungen.loeschen', true);
  const byAnnahme = M.saveRoleRights(s, 'a2', d);
  check('AC4', 'Ohne Verwaltungsrecht speichert niemand Rechte', !byAnnahme.ok && byAnnahme.errors[0] === 'Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.' &&
    !M.role(s, 'r-annahme').grants['abholungen.loeschen']);
  check('AC4', 'Ohne Verwaltungsrecht zeigen Rollen- und Benutzerseite „Kein Zugriff“',
    render(s, { actor: 'a2' }, '#/rollen').includes('id="denied"') && !render(s, { actor: 'a2' }, '#/rollen').includes('roles-table') &&
    render(s, { actor: 'a2' }, '#/benutzer').includes('id="denied"'));

  const v = verwalterState();
  const k = M.openEditor(v, 'r-annahme');
  M.toggle(k, 'abholungen.exportieren', true);
  const beyond = M.saveRoleRights(v, 'a9', k);
  check('AC4', 'Rechte einer Rolle über die eigenen hinaus werden abgelehnt und nichts gespeichert',
    !beyond.ok && beyond.errors[0] === 'Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen als Datei ausgeben.' &&
    !M.role(v, 'r-annahme').grants['abholungen.exportieren'], beyond.errors && beyond.errors[0]);
  const own = M.openEditor(v, 'r-pflege');
  M.toggle(own, 'abholungen.erfassen', true);
  check('AC4', 'Auch die eigene Rolle bekommt keine Rechte über die eigenen hinaus',
    !M.saveRoleRights(v, 'a9', own).ok && !M.role(v, 'r-pflege').grants['abholungen.erfassen']);
  const before = JSON.stringify(v);
  const tour = M.saveAccount(v, 'a9', 'a10', { roles: ['r-tourteam', 'r-annahme'], tours: ['c2'] });
  check('AC4', 'Vergabe von Rolle und Tour über die eigene Reichweite: Meldung nennt Rechte und Tour Süd, nichts geändert',
    !tour.ok && tour.errors[0] === 'Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen erfassen, Abholungen suchen und lesen, Abholungen korrigieren, Sammeltour Tour Süd.' &&
    JSON.stringify(v) === before && !M.tourDetail(v, 'a10', 'c2', '').ok, tour.errors && tour.errors[0]);
  check('AC4', 'Tourzuordnung nur für Tour Süd wird ebenso abgelehnt, für die eigene Tour Nord gelingt sie',
    !M.saveAccount(v, 'a9', 'a10', { roles: ['r-tourteam'], tours: ['c2'] }).ok && M.saveAccount(v, 'a9', 'a10', { roles: ['r-tourteam'], tours: ['c1'] }).ok &&
    M.tourDetail(v, 'a10', 'c1', '').ok);
  const vv = verwalterState();
  M.account(vv, 'a10').tours = ['c2'];
  M.account(vv, 'a10').roles = [];
  check('AC4', 'Eine Rolle, die über eine schon gesetzte fremde Tour Zugriff gäbe, wird ebenso abgelehnt',
    M.saveAccount(vv, 'a9', 'a10', { roles: ['r-tourteam'], tours: ['c2'] }).errors[0] === 'Sie können nur Rechte vergeben, die Sie selbst haben: Sammeltour Tour Süd.');
  check('AC4', 'Das eigene Konto ist in der Benutzerverwaltung gesperrt',
    M.saveAccount(v, 'a9', 'a9', { roles: ['r-orga'], tours: [] }).errors[0] === 'Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.' && same(M.account(v, 'a9').roles, ['r-pflege', 'r-tourteam']));
  const remove = M.openEditor(v, 'r-annahme');
  M.toggle(remove, 'abholungen.aendern', false);
  check('AC4', 'Entziehen geht auch ohne die entzogenen Rechte selbst zu haben', M.saveRoleRights(v, 'a9', remove).ok);

  const l = lastAdminState(true);
  const last = M.openEditor(l, 'r-orga');
  M.toggle(last, 'verwaltung.konten', false);
  const lastRes = M.saveRoleRights(l, 'a1', last);
  check('AC4', 'Gesperrtes zweites Verwaltungskonto und SuperUser zählen nicht: der letzte nutzbare Zugang bleibt, nichts wird gespeichert',
    !lastRes.ok && lastRes.errors[0] === M.LAST_ADMIN && M.rightCount(M.role(l, 'r-orga')) === 17, lastRes.errors && lastRes.errors[0]);
  const l2 = lastAdminState(false);
  const last2 = M.openEditor(l2, 'r-orga');
  M.toggle(last2, 'verwaltung.konten', false);
  check('AC4', 'Mit einem nutzbaren zweiten Verwaltungskonto gelingt derselbe Entzug', M.saveRoleRights(l2, 'a1', last2).ok);
  const l3 = lastAdminState(true);
  addAccount(l3, 'a14', 'zweit@beispiel.de', ['r-pflege'], [], { confirmed: false });
  const viaRole = M.saveAccount(l3, 'a14', 'a1', { roles: [], tours: [] });
  check('AC4', 'Auch über eine Rollenzuordnung lässt sich der letzte nutzbare Zugang nicht entfernen; ohne Folge für ihn gelingt sie',
    !viaRole.ok && viaRole.errors[0] === M.LAST_ADMIN && same(M.account(l3, 'a1').roles, ['r-orga']) &&
    M.saveAccount(lastAdminState(true), 'a1', 'a11', { roles: [], tours: [] }).ok, JSON.stringify(viaRole));

  // Übergang.
  const store = M.legacyStore();
  const snapshot = JSON.stringify(store);
  const ok = M.activate(store, M.DEFAULT_CONFIG);
  check('AC4', 'Übergang am Bestand: eingeschaltet mit der Meldung der Spezifikation',
    ok.status === 'aktiviert' && ok.message === 'Rollenrechte eingeschaltet: Orga 17 Rechte, Annahme 3 Rechte, Tourteam 2 Rechte.' && spec.includes(`„${ok.message}“`), ok.message);
  const tt = M.roleByName(ok.store, 'Tourteam');
  check('AC4', 'Übergang erhält Konten und Rollenzuordnungen, legt Tourteam ohne Konten an, SuperUser in Orga bekommt kein Fachrecht',
    same(ok.store.accounts, JSON.parse(snapshot).accounts) && tt.grants['sammlung.lesen'] === 'zugeordnet' && M.accountsWithRole(ok.store, tt.id).length === 0 &&
    M.account(ok.store, 'su').roles.includes('r-orga') && Object.keys(M.effective(ok.store, 'su')).length === 0 && Object.keys(M.effective(ok.store, 'a1')).length === 17 &&
    JSON.stringify(store) === snapshot);
  M.roleByName(ok.store, 'Annahme').grants['abholungen.loeschen'] = 'alle';
  const twice = M.activate(ok.store, { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Annahme', Annahme: 'Orga', Tourteam: 'Tourteam' } });
  check('AC4', 'Zweiter Start ändert nichts, auch bei geänderter Konfiguration: Annahme 4, Orga 17 Rechte',
    twice.status === 'bereits aktiv' && twice.store === ok.store && M.rightCount(M.roleByName(ok.store, 'Annahme')) === 4 &&
    M.rightCount(M.roleByName(ok.store, 'Orga')) === 17 && spec.includes(`„${twice.message}“`), twice.message);
  const named = M.activate(M.legacyStore(), { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Orga', Annahme: 'Annahme', Tourteam: 'Fahrteam' } });
  check('AC4', 'Eine eingetragene, noch nicht vorhandene Zielrolle wird ohne Konten angelegt',
    named.status === 'aktiviert' && M.rightCount(M.roleByName(named.store, 'Fahrteam')) === 2 && !M.roleByName(named.store, 'Tourteam'));
  const aborts = [
    ['fehlendes Konto', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'chefin@beispiel.de' }, x => x, 'Das Verwaltungskonto chefin@beispiel.de gibt es nicht.'],
    ['SuperUser', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'SuperUser' }, x => x, 'Das Konto „SuperUser“ kann nicht Verwaltungskonto sein.'],
    ['unbestätigte E-Mail', M.DEFAULT_CONFIG, x => { x.accounts[0].confirmed = false; return x; }, 'Das Verwaltungskonto orga@beispiel.de hat keine bestätigte E-Mail.'],
    ['ohne Passwort', M.DEFAULT_CONFIG, x => { x.accounts[0].hasPassword = false; return x; }, 'Das Verwaltungskonto orga@beispiel.de hat kein Passwort.'],
    ['gesperrt', M.DEFAULT_CONFIG, x => { x.accounts[0].locked = true; return x; }, 'Das Verwaltungskonto orga@beispiel.de ist gesperrt.'],
    ['ohne Orga-Rolle', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'annahme@beispiel.de' }, x => x, 'Das Verwaltungskonto annahme@beispiel.de hat die Rolle „Orga“ nicht.'],
    ['fehlende Rolle für Annahme', missingIncomplete, x => x, 'Für die Vorlage Annahme ist keine Rolle eingetragen.'],
    ['fehlende Rolle für Tourteam', { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Orga', Annahme: 'Annahme' } }, x => x, 'Für die Vorlage Tourteam ist keine Rolle eingetragen.'],
    ['eine Rolle für zwei Vorlagen', { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Orga', Annahme: 'Orga', Tourteam: 'Tourteam' } }, x => x, 'Eine Rolle ist mehreren Vorlagen zugeordnet.'],
    ['ohne Eintrag', null, x => x, 'Es ist kein Verwaltungskonto eingetragen.']
  ];
  aborts.forEach(([name, config, prep, reason]) => {
    const stx = prep(M.legacyStore());
    const beforeX = JSON.stringify(stx);
    const res = M.activate(stx, config);
    check('AC4', `Übergang bricht ab (${name}), nennt den Grund und schreibt nichts`,
      res.status === 'abgebrochen' && res.message.startsWith('Rollenrechte sind nicht eingeschaltet: ') && res.message.includes(reason) &&
      JSON.stringify(res.store) === beforeX && res.store.roles.every(r => Object.keys(r.grants).length === 0) && !M.roleByName(res.store, 'Tourteam') && !res.store.active, res.message);
  });
  const both = M.activate(M.legacyStore(), { verwaltungskonto: 'SuperUser', rollen: { Orga: 'Orga' } });
  check('AC4', 'Ein Abbruch nennt alle Gründe auf einmal',
    both.message === 'Rollenrechte sind nicht eingeschaltet: Das Konto „SuperUser“ kann nicht Verwaltungskonto sein. Für die Vorlage Annahme ist keine Rolle eingetragen. Für die Vorlage Tourteam ist keine Rolle eingetragen.', both.message);
  const aborted = M.activate(M.legacyStore(), missingIncomplete).store;
  check('AC4', 'Nach einem Abbruch gilt die Gleichbehandlung von heute; Dateien nur mit Anmeldung',
    M.request(aborted, 'a2', 'GET', '/export/registrations/csv').status === 200 && M.request(aborted, null, 'GET', '/export/registrations/csv').status === 401 &&
    M.searchPickups(aborted, 'a3', 'Ahorn').ok);
  check('AC4', 'Die Spezifikation beschreibt Verwaltungsregeln, Übergang und Abbruchgründe',
    ['Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.', 'Sie können nur Rechte vergeben, die Sie selbst haben: <fehlende Rechte und Touren>.',
      'Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.', M.LAST_ADMIN, 'Nutzbar ist ein Konto mit bestätigter E-Mail und Passwort, ohne laufende Sperre und nicht „SuperUser“.',
      'Das eingebaute Konto „SuperUser“ hat nie ein Fachrecht', 'für jede der drei Vorlagen Orga, Annahme und Tourteam eine eigene eingetragene Rolle',
      'Maßgeblich ist, was jedes betroffene Konto danach tatsächlich erreicht'].every(t => spec.includes(t)));
}

// ---------- AC7: eigenständiges HTML ----------
{
  check('AC7', 'mockup.html ist ein deutsches HTML-Dokument mit Viewport',
    html.startsWith('<!doctype html>') && html.includes('<html lang="de">') && html.includes('name="viewport"'));
  check('AC7', 'Keine fremden Quellen und kein Netzzugriff',
    !/https?:\/\//.test(html) && !/<link\b/i.test(html) && !/\bsrc\s*=/.test(html) && !/@import/.test(html) &&
    !/\b(fetch|XMLHttpRequest|WebSocket|EventSource|sendBeacon|import\()/.test(html));
  check('AC7', 'Alle Konten sind synthetisch', M.seed().accounts.every(a => a.email.endsWith('@beispiel.de')) && M.legacyStore().accounts.every(a => a.email === 'SuperUser' || a.email.endsWith('@beispiel.de')));
  const s = fresh();
  const pagesOk = V.PAGES.every(p => render(s, {}, p.href).includes('id="page-title"'));
  check('AC7', 'Alle Entwurfsseiten rendern ohne DOM: Rollen, Benutzer, Wirkung, Katalog, Startbelegung, Übergang', pagesOk && V.PAGES.length === 6);
  const annahme = render(s, { account: 'a2' }, '#/wirkung');
  check('AC7', 'Wirkung für annahme@: mindestens ein erlaubter und ein gesperrter Fall',
    /Abholung erfassen<\/td>.*?<span class="ok">Erlaubt<\/span> – Erlaubt über Annahme/.test(annahme) &&
    /Abholung löschen<\/td>.*?<span class="no">Gesperrt<\/span> – Ihrem Konto fehlt das Recht „Abholungen löschen“\./.test(annahme));
  const d = M.openEditor(s, 'r-annahme');
  M.toggle(d, 'abholungen.loeschen', true);
  M.saveRoleRights(s, 'a1', d);
  check('AC7', 'Nach dem Speichern ist „Abholung löschen“ für annahme@ erlaubt',
    /Abholung löschen<\/td>.*?<span class="ok">Erlaubt<\/span>/.test(render(s, { account: 'a2' }, '#/wirkung')));
  const team = render(fresh(), { account: 'a3', tour: 'c2' }, '#/wirkung');
  check('AC7', 'Tourdetail im Entwurf: Tour Süd für team-nord@ gesperrt', team.includes('<div class="denied" id="tour-detail"><p>Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet.'));
  const teamNord = render(fresh(), { account: 'a3', tour: 'c1' }, '#/wirkung');
  check('AC7', 'Wirkung für team-nord@: Kopf mit Fahrzeug, nur PDF, Vorschau mit Summe, kein „Team bearbeiten“',
    teamNord.includes('Fahrzeug: Pritsche 1') && /<option value="pdf" selected>PDF<\/option><\/select>/.test(teamNord) && !teamNord.includes('value="csv"') &&
    teamNord.includes('Summe Bäume: 3') && !teamNord.includes('Team bearbeiten'));
  const neu = render(fresh(), { account: 'a7' }, '#/wirkung');
  check('AC7', 'Wirkung für neu@: Menü nur Profil und Abmelden, Start nur der Hinweis',
    neu.includes('<p id="menu">Menü: Profil, Abmelden.</p>') && neu.includes(`<p id="start">${M.NO_RIGHTS}</p>`));
  const users = render(verwalterState(), { actor: 'a9', target: 'a10' }, '#/benutzer');
  check('AC7', 'Benutzerformular zeigt Rollen und Sammeltouren als Haken',
    users.includes('<legend>Rollen</legend>') && users.includes('<legend>Sammeltouren</legend>') && users.includes('id="tour-c2" name="tour" value="c2"') &&
    users.includes('id="role-r-tourteam" name="role" value="r-tourteam" checked'));
  const usersErr = render(verwalterState(), { actor: 'a9', target: 'a10', accountErrors: ['Fehler X'] }, '#/benutzer');
  check('AC7', 'Benutzerformular zeigt eine Ablehnung oben', usersErr.includes('id="account-errors"') && usersErr.includes('Fehler X'));
  const katalog = render(fresh(), {}, '#/katalog');
  check('AC7', 'Katalogseite zeigt jede Kennung, jede Bezeichnung und das Inventar',
    M.CATALOG.every(r => katalog.includes(`<code>${r.id}</code>`) && katalog.includes(r.label.replace(/&/g, '&amp;'))) &&
    M.ROUTES.every(r => katalog.includes(r.path.replace(/&/g, '&amp;').replace(/'/g, '&#39;'))) && M.SERVICE.every(x => katalog.includes(`<code>${x.name}</code>`)));
  const matrixPage = render(fresh(), {}, '#/matrix');
  check('AC7', 'Startbelegungsseite zeigt jede Zelle', M.matrix().every(r => {
    const row = (matrixPage.match(new RegExp(`<tr data-right="${r.id.replace('.', '\\.')}">(.*?)</tr>`)) || [])[1] || '';
    return same([...row.matchAll(/<td>(.*?)<\/td>/g)].map(m => m[1]), r.cells);
  }));
  const ueb = render(fresh(), { activation: M.activate(M.legacyStore(), M.DEFAULT_CONFIG) }, '#/uebergang');
  check('AC7', 'Übergangsseite zeigt das Ergebnis mit Rollen, Rechten und SuperUser ohne Fachrecht',
    ueb.includes('Rollenrechte eingeschaltet: Orga 17 Rechte') && ueb.includes('<td>Tourteam</td><td class="num">2</td>') && ueb.includes('SuperUser: kein Fachrecht.'));
  const uebAbort = render(fresh(), { activation: M.activate(M.legacyStore(), missingIncomplete) }, '#/uebergang');
  check('AC7', 'Übergangsseite zeigt den Abbruch bei fehlender Rolle für Annahme', uebAbort.includes('Für die Vorlage Annahme ist keine Rolle eingetragen.') && !uebAbort.includes('<td>Tourteam</td>'));
}

// ---------- AC8: Paket, Szenarien, Vorschlag, Übereinstimmung ----------
{
  const parsed = {};
  for (const [cap, text] of Object.entries(deltas)) {
    parsed[cap] = {};
    let req = null, sc = null;
    text.split('\n').forEach(line => {
      const r = line.match(/^### Requirement: (.+)$/);
      const c = line.match(/^#### Scenario: (.+)$/);
      if (r) { req = r[1]; sc = null; parsed[cap][req] = {}; return; }
      if (c && req) { sc = c[1]; parsed[cap][req][sc] = []; return; }
      if (req && sc && /^- \*\*(GIVEN|WHEN|THEN|AND)\*\* /.test(line)) parsed[cap][req][sc].push(line);
      else if (/^## /.test(line)) { req = null; sc = null; }
    });
  }
  const scenarioText = (cap, req, sc) => ((parsed[cap] || {})[req] || {})[sc];
  const all = Object.entries(parsed).flatMap(([cap, reqs]) => Object.entries(reqs).flatMap(([req, scs]) => Object.keys(scs).map(sc => `${cap} / ${req} / ${sc}`)));
  check('AC8', 'Deltas: zwei Fähigkeiten, nur ADDED Requirements, jede Anforderung mit Szenario',
    same(capabilities, ['rollenrechte', 'zugriffsschutz']) && Object.values(deltas).every(t => t.startsWith('## ADDED Requirements\n') && !/^## (MODIFIED|REMOVED)/m.test(t)) &&
    Object.values(parsed).every(reqs => Object.values(reqs).every(scs => Object.keys(scs).length > 0)));
  check('AC8', 'Jedes Szenario hat genau ein GIVEN, ein WHEN und ein THEN in dieser Reihenfolge',
    Object.values(parsed).every(reqs => Object.values(reqs).every(scs => Object.values(scs).every(lines => {
      const k = lines.map(l => l.match(/\*\*(\w+)\*\*/)[1]).filter(x => x !== 'AND');
      return same(k, ['GIVEN', 'WHEN', 'THEN']) && lines[0].includes('**GIVEN**');
    }))));
  const longSteps = Object.entries(parsed).flatMap(([cap, reqs]) => Object.entries(reqs).flatMap(([req, scs]) => Object.entries(scs).flatMap(([name, lines]) => {
    const steps = [];
    lines.forEach(l => { if (l.includes('**AND**') && steps.length) steps[steps.length - 1] += ' ' + l; else steps.push(l); });
    return steps.filter(s => Buffer.byteLength(s, 'utf8') > 500).map(() => `${cap} / ${req} / ${name}`);
  })));
  check('AC8', 'Jeder Schritt samt seiner AND-Zeilen hat höchstens 500 Zeichen', longSteps.length === 0, longSteps.join('; '));

  check('AC8', 'work-packages.json: ein gemeinsames Paket P1 der Stufe L mit Pflichtfeldern',
    Array.isArray(packages) && packages.length === 1 && packages[0].id === 'P1' && packages[0].tier === 'L' && same(packages[0].dependsOn, []) &&
    packages.every(p => ['title', 'description', 'criteria'].every(k => typeof p[k] === 'string' && p[k].length > 20) && same(p.examples, [])));
  const refs = packages.flatMap(p => p.scenarios.map(x => ({ p: p.id, ...x, key: `${x.spec} / ${x.requirement} / ${x.scenario}` })));
  check('AC8', 'Höchstens 12 Szenarien je Paket, IDs E1, E2, … je Paket',
    packages.every(p => p.scenarios.length >= 1 && p.scenarios.length <= 12 && p.scenarios.every((x, i) => x.id === `E${i + 1}`)));
  const unknown = refs.filter(r => !scenarioText(r.spec, r.requirement, r.scenario)).map(r => `${r.p} ${r.id}`);
  check('AC8', 'Jedes Paketszenario nennt Fähigkeit, Anforderung und Szenario genau wie in den Deltas', unknown.length === 0, unknown.join('; '));
  const counts = all.map(k => [k, refs.filter(r => r.key === k).length]);
  check('AC8', `Jedes der ${all.length} Szenarien gehört zu genau einem Paket`, counts.every(([, n]) => n === 1), counts.filter(([, n]) => n !== 1).map(([k, n]) => `${k}: ${n}`).join('; '));
  check('AC8', 'Das Paket nennt Issue 21, Pull Request 27 und die Freigabe als Voraussetzungen, ohne fremde Paket-ID',
    packages.every(p => /Issue 21 \(Pull Request 27\)/.test(p.description) && /freigegeben/.test(p.description)) && !/#\d/.test(JSON.stringify(packages)));
  check('AC8', 'Kriterien decken AC1 bis AC6 ab und nennen die Dokumentation', ['AC1', 'AC2', 'AC3', 'AC4', 'AC5', 'AC6'].every(a => packages[0].criteria.includes(a)) && /README und Pilotanleitung/.test(packages[0].criteria));
  check('AC8', 'Das Paket begründet Stufe L, vereint Vergabe, Startbelegung und Durchsetzung und hat keinen ruhenden Zwischenstand',
    /Stufe L, weil Vergabe, Startbelegung und Durchsetzung/.test(packages[0].description) && /Übergang mit Startbelegung/.test(packages[0].description) &&
    /README und Pilotanleitung/.test(packages[0].description) && /ruhende Zwischenversion/.test(proposal) && !/bleibt es ruhend|bleibt nach dem Einbau wirkungslos/.test(proposal + JSON.stringify(packages)));

  // Meldungen und Ergebnisse der Szenarien stammen aus dem Entwurf.
  const sc = (cap, req, name) => (scenarioText(cap, req, name) || []).join('\n');
  // E1: Haken setzen, abbrechen, erneut öffnen, anderen Haken setzen, speichern.
  const e1 = sc('rollenrechte', 'Rechte einer Rolle bearbeiten', 'Abbrechen verwirft, Speichern bleibt');
  const sa = fresh();
  const d1 = M.openEditor(sa, 'r-annahme'); M.toggle(d1, 'abholungen.loeschen', true);
  const cancelled = M.rightCount(M.role(sa, 'r-annahme')) === 3 && !M.role(sa, 'r-annahme').grants['abholungen.loeschen'];
  const d2 = M.openEditor(sa, 'r-annahme'); M.toggle(d2, 'sammlung.ausdruck', true);
  const saved1 = M.saveRoleRights(sa, 'a1', d2);
  const reopened = M.openEditor(sa, 'r-annahme');
  const page1 = render(sa, { draft: reopened }, '#/rollen/r-annahme');
  check('AC8', 'E1: Abbrechen verwirft, Speichern, Meldung, Konten, Sperrhinweis und fünf Haken wie im Entwurf',
    cancelled && saved1.ok && e1.includes(`„${saved1.message}“`) && Object.keys(reopened.grants).length === 5 && !reopened.grants['abholungen.loeschen'] &&
    e1.includes('genau fünf Haken, keinen bei „Abholungen löschen“') &&
    [`Konten mit dieser Rolle: ${M.accountsWithRole(sa, 'r-annahme').join(', ')}.`, M.lockReason(reopened, 'sammlung.lesen')].every(t => e1.includes(t) && page1.includes(t)) &&
    M.lockReason(reopened, 'sammlung.lesen') === 'Wird für „Tour als PDF ausdrucken“ gebraucht.' && e1.includes('„privilegiert“'), saved1.message);
  const e2 = sc('rollenrechte', 'Rechtekatalog', 'Konto ohne Fachrecht hat nur die Profilaktionen');
  check('AC8', 'E2: Hinweis, Menü und Felder des eigenen Kontos wie im Entwurf',
    e2.includes(`„${M.NO_RIGHTS}“`) && same(M.menuFor(fresh(), 'a7'), ['Profil', 'Abmelden']) && e2.includes('nur „Profil“ und „Abmelden“') &&
    e2.includes('mit Id, UserName, Email, EmailConfirmed und einer leeren Rollenliste') && e2.includes('liefert die Adresse 403') && e2.includes('$select=SecurityStamp 400'));
  const e3 = sc('rollenrechte', 'Verwaltung ohne Selbstvergabe', 'Keine Vergabe über die eigenen Rechte');
  check('AC8', 'E3: Ablehnung wie im Entwurf',
    e3.includes(`„${M.saveAccount(verwalterState(), 'a9', 'a10', { roles: ['r-tourteam', 'r-annahme'], tours: ['c2'] }).errors[0]}“`) && e3.includes("ApplicationUsers('<Id von helfer@beispiel.de>')"));
  // E4: eigenes Konto über die Identity-Adresse, danach Benutzerliste mit festgelegten Feldern.
  const e4 = sc('rollenrechte', 'Verwaltung ohne Selbstvergabe', 'Eigenes Konto über die Identity-Adresse');
  const sv = fresh();
  addRole(sv, 'r-pflege', 'Kontenpflege', { 'verwaltung.konten': 'alle' });
  addAccount(sv, 'a9', 'verwalter@beispiel.de', ['r-pflege']);
  const svBefore = JSON.stringify(sv);
  const selfPatch = M.request(sv, 'a9', 'PATCH', "/odata/Identity/ApplicationUsers('a9')");
  const selfForm = M.saveAccount(sv, 'a9', 'a9', { roles: ['r-pflege', 'r-orga'], tours: [] });
  const list = M.request(sv, 'a9', 'GET', '/odata/Identity/ApplicationUsers?$expand=Roles');
  check('AC8', 'E4: eigenes Konto 403 mit Meldung, Bestand unverändert, Benutzerliste mit festgelegten Feldern, Sicherheitsstempel 400',
    selfPatch.status === 403 && selfPatch.text === M.OWN_ACCOUNT && !selfForm.ok && selfForm.errors[0] === M.OWN_ACCOUNT && JSON.stringify(sv) === svBefore &&
    e4.includes(`die Antwort ist 403 mit „${M.OWN_ACCOUNT}“`) && e4.includes("ApplicationUsers('<Id von verwalter@beispiel.de>')") &&
    list.status === 200 && same(list.fields, M.ADMIN_ACCOUNT_FIELDS) && e4.includes('nur Id, UserName, Email, EmailConfirmed, LockoutEnd, Rollen und Sammeltouren') &&
    M.request(sv, 'a9', 'GET', '/odata/Identity/ApplicationUsers?$expand=Roles&$select=SecurityStamp').status === 400 && e4.includes('$select=SecurityStamp antwortet 400'),
    JSON.stringify([selfPatch, list.status]));
  const e5 = sc('rollenrechte', 'Verwaltung ohne Selbstvergabe', 'Letzter nutzbarer Verwaltungszugang bleibt');
  check('AC8', 'E5: Meldung wie im Entwurf, mit gesperrtem zweitem Konto und SuperUser', e5.includes(`„${M.LAST_ADMIN}“`) && e5.includes('gesperrt') && e5.includes('SuperUser hat die Rolle Orga'));
  const e6 = sc('rollenrechte', 'Startbelegung', 'Einschalten schreibt die Startbelegung');
  check('AC8', 'E6: Meldung des Übergangs, SuperUser in Orga ohne Fachrecht',
    e6.includes(`„${M.activate(M.legacyStore(), M.DEFAULT_CONFIG).message}“`) && e6.includes('Orga (orga@beispiel.de und SuperUser)') && e6.includes('hat aber kein Fachrecht'));
  // E7: erster Start mit nutzbarem Konto und fehlender Vorlage, zweiter Start mit allen drei Vorlagen und gesperrtem Konto.
  const e7 = sc('rollenrechte', 'Übergang für bestehende Installationen', 'Unvollständige Einrichtung bricht ab');
  const ls = M.legacyStore();
  const lsBefore = JSON.stringify(ls);
  const first = M.activate(ls, missingIncomplete);
  const firstUnchanged = JSON.stringify(first.store) === lsBefore;
  M.account(first.store, 'a1').locked = true;
  const lockedBefore = JSON.stringify(first.store);
  const second = M.activate(first.store, M.DEFAULT_CONFIG);
  check('AC8', 'E7: fehlende Vorlage allein und gesperrtes Konto allein brechen je ab und schreiben nichts; Datei, Upload und Anmeldung wie beschrieben',
    first.status === 'abgebrochen' && first.message === 'Rollenrechte sind nicht eingeschaltet: Für die Vorlage Annahme ist keine Rolle eingetragen.' &&
    e7.includes(`„${first.message}“`) && firstUnchanged &&
    second.status === 'abgebrochen' && second.message === 'Rollenrechte sind nicht eingeschaltet: Das Verwaltungskonto orga@beispiel.de ist gesperrt.' &&
    e7.includes(`Start 2 nur „${second.message}“`) &&
    JSON.stringify(second.store) === lockedBefore && second.store.roles.every(r => Object.keys(r.grants).length === 0) && !M.roleByName(second.store, 'Tourteam') && !second.store.active &&
    M.request(second.store, 'a2', 'GET', '/export/registrations/csv').status === 200 && M.request(second.store, 'a2', 'POST', '/upload/image').status === 403 &&
    M.request(second.store, null, 'GET', '/export/registrations/csv').status === 401 &&
    e7.includes('bekommt für POST /upload/image 403') && e7.includes('liefert /export/registrations/csv 401'), first.message + ' | ' + second.message);
  const e8 = sc('rollenrechte', 'Übergang für bestehende Installationen', 'Zweiter Start ändert nichts');
  check('AC8', 'E8: Meldung des zweiten Starts wie im Entwurf', e8.includes('„Rollenrechte sind schon eingeschaltet. Nichts wurde geändert.“'));
  // E9: einer von zwei Rollen wird dem Konto entzogen.
  const e9 = sc('zugriffsschutz', 'Rechte aus allen Rollen', 'Entzug einer von zwei Rollen');
  const lr = fresh();
  const dropOrga = M.saveAccount(lr, 'a1', 'a5', { roles: ['r-annahme'], tours: [] });
  check('AC8', 'E9: Suche über Annahme, Abholungsdatei 403, keine Geldsummen nach Entzug der Rolle Orga',
    dropOrga.ok && M.searchPickups(lr, 'a5', 'Ahorn').rows.map(r => r.name).join() === 'Anna Ahorn' && e9.includes('zeigt Anna Ahorn') &&
    M.request(lr, 'a5', 'GET', '/export/registrations/csv').status === 403 && e9.includes('GET /export/registrations/csv mit dem bisherigen Cookie liefert 403') &&
    !M.startView(lr, 'a5').sections.includes('Einnahmen') && same(M.account(lr, 'a5').roles, ['r-annahme']), JSON.stringify(dropOrga));
  // E10: erster und letzter Entzug desselben Rechts bei derselben Anmeldung.
  const e10 = sc('zugriffsschutz', 'Entzug wirkt ab der nächsten Fachaktion', 'Erster und letzter Entzug eines doppelt vergebenen Rechts');
  const k = thekeState(); withdraw(k, 'r-erf', 'abholungen.lesen');
  const firstOk = M.searchPickups(k, 'a8', 'Ahorn').rows.map(r => r.name).join();
  withdraw(k, 'r-kasse', 'abholungen.lesen');
  const afterLast = M.savePickup(k, 'a8', { name: 'Clara Ceder', street: 'Ahornweg', house: 7 });
  check('AC8', 'E10: erste Suche gelingt, zweite gesperrt, Erfassen ohne Tourverweis, Geldsummen bleiben',
    e10.includes('die erste Suche zeigt Anna Ahorn') && firstOk === 'Anna Ahorn' && e10.includes(`„${M.searchPickups(k, 'a8', 'Ahorn').message}“`) &&
    M.request(k, 'a8', 'GET', '/registrations').status === 403 && e10.includes('GET /registrations mit dem bisherigen Cookie') &&
    afterLast.ok && afterLast.stay && afterLast.link === null && e10.includes(`„${afterLast.message}“ ohne Link zur Tour`) &&
    M.startView(k, 'a8').sections.includes('Einnahmen') && M.startView(k, 'a8').sections.includes('Spenden'), JSON.stringify(afterLast));
  // E11: eigene Tour lesen und drucken, fremde Tour gesperrt.
  const e11 = sc('zugriffsschutz', 'Serverprüfung bei jedem Zugriff', 'Tourteam öffnet und druckt die eigene Tour');
  const south = M.tourDetail(fresh(), 'a3', 'c2', '');
  check('AC8', 'E11: Kopf, Summe, Formate, fremde Tour und Statuscodes wie im Entwurf',
    e11.includes('„Pritsche 1“') && e11.includes(`„${M.tourOutput(fresh(), 'a3', 'c1', 'pdf').total}“`) && e11.includes('nur PDF ist wählbar, CSV, Excel: 403') &&
    same(M.exportFormats(fresh(), 'a3', 'c1'), ['pdf']) &&
    ['csv', 'excel'].every(f => M.request(fresh(), 'a3', 'GET', `/export/collectiontours/c1/registrations/${f}`).status === 403) &&
    e11.includes('Filter auf Mail, Phone oder Donation: 400') &&
    ['Mail', 'Phone', 'Donation'].every(f => M.request(fresh(), 'a3', 'GET', `/export/collectiontours/c1/registrations/pdf?$filter=${f} ne null`).status === 400) &&
    !south.ok && south.rows.length === 0 && e11.includes(`Tour Süd zeigt „${south.message}“ ohne Abholung`) && spec.includes(`„${south.message}“ und keine Abholung`) &&
    M.request(fresh(), 'a3', 'GET', '/export/collectiontours/c2/registrations/pdf').status === 403 &&
    M.request(fresh(), 'a3', 'GET', '/export/registrations/csv').status === 403 && M.request(fresh(), 'a3', 'GET', '/export/collectiontours/c1/registrations/pdf').status === 200 &&
    e11.includes('ihr PDF, /export/registrations/csv: 403 ohne Datei') && e11.includes('Vorschau und PDF: Kopf'));
  const e12 = sc('zugriffsschutz', 'Löschen mit Folgen', 'Abgewiesenes Löschen ändert nichts');
  check('AC8', 'E12: Meldung und Bestand wie im Entwurf',
    e12.includes(`„${M.deleteStreet(stammState(), 'a12', 's1').message}“`) && e12.includes('vier Abholungen mit 6 Bäumen und 58 Euro'));
  const mails = [...JSON.stringify(packages).concat(Object.values(deltas).join('\n')).matchAll(/[\w.-]+@[\w-]+(?:\.[\w-]+)+/g)].map(m => m[0]);
  check('AC8', 'Alle Konten in Paket und Szenarien sind synthetisch', mails.length > 0 && mails.every(m => m.endsWith('@beispiel.de')), mails.filter(m => !m.endsWith('@beispiel.de')).join());

  // Vorschlag für den Owner.
  const words = x => x.split(/\s+/).filter(Boolean).length;
  const sections = [...proposal.matchAll(/^## (.+)$/gm)].map(m => m[1]);
  const short = (proposal.split('## Kurz gesagt')[1] || '').split(/\n## /)[0];
  check('AC8', 'proposal.md beginnt mit „Kurz gesagt“, höchstens 300 Wörter, ohne Kennungen, Tabellen und Backticks',
    proposal.startsWith('## Kurz gesagt\n') && words(short) <= 300 && !/[`|]/.test(short) && !/\b[a-z]+\.[a-z]+\b/.test(short), `${words(short)} Wörter`);
  check('AC8', 'Die Kurzfassung nennt das Mitvergeben des Leserechts und die Folgen eines Abbruchs',
    /Leserecht des Bereichs/.test(short) && /bricht der Wechsel ab/.test(short) && /Ohne Anmeldung gibt es aber keine Datei mehr/.test(short));
  check('AC8', 'proposal.md hat höchstens 3000 Wörter', words(proposal) <= 3000, `${words(proposal)} Wörter`);
  check('AC8', 'proposal.md hat die geforderten Abschnitte',
    same(sections.slice(0, 6), ['Kurz gesagt', 'Ziel und Nutzer', 'Umfang und Abgrenzung', 'Ablauf', 'Entscheidungen', 'Arbeitspakete']));
  const blocks = [proposal, ...Object.values(deltas)].flatMap(x => [...x.matchAll(/```(\w*)\n([\s\S]*?)```/g)]);
  check('AC8', 'Höchstens drei Diagramme als Text, je höchstens 72 Zeichen und 30 Zeilen',
    blocks.length <= 3 && blocks.every(b => b[1] === 'text' && b[2].split('\n').length <= 31 && b[2].split('\n').every(l => [...l].length <= 72)));
}

console.log(failed ? `\n${failed} Prüfung(en) fehlgeschlagen.` : '\nAlle Prüfungen bestanden.');
process.exit(failed ? 1 : 0);
