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

  const s = M.seed();
  const st = M.createRole(s, 'a1', 'Neue Rolle');
  check('AC6', 'Eine neu angelegte Rolle hat kein Recht', st.ok && M.rightCount(st.role) === 0 && st.message === 'Rolle angelegt: Neue Rolle.');
  // Jedes synthetische Konto gegen die Matrix: erlaubt genau dann, wenn eine seiner Rollen das Recht hat.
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
}

// ---------- AC1: Rechte einer Rolle bearbeiten ----------
{
  const s = M.seed();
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

  M.toggle(d, 'abholungen.loeschen', true);
  const saved = M.saveRoleRights(s, 'a1', d);
  check('AC1', 'Haken bei „Abholungen löschen“ und Speichern meldet „Rechte gespeichert: Annahme, 4 Rechte.“',
    saved.ok && saved.message === 'Rechte gespeichert: Annahme, 4 Rechte.', saved.message || JSON.stringify(saved.errors));
  const again = M.openEditor(s, 'r-annahme');
  check('AC1', 'Erneutes Öffnen zeigt dieselbe Auswahl mit vier Haken',
    same(Object.keys(again.grants).sort(), ['abholungen.aendern', 'abholungen.erfassen', 'abholungen.lesen', 'abholungen.loeschen']));
  const list = render(s, { message: saved.message }, '#/rollen');
  check('AC1', 'Die Rollenliste zeigt die Meldung und bei Annahme 4 Rechte',
    list.includes('role="status" id="status">Rechte gespeichert: Annahme, 4 Rechte.</p>') &&
    /<tr data-role="r-annahme"><td>Annahme<\/td><td class="num">3<\/td><td class="num" data-cell="count">4<\/td>/.test(list));
  check('AC1', 'Die Rollenseite ersetzt den Hinweis zur Gleichbehandlung',
    list.includes('Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.') &&
    spec.includes('„Rollen bestimmen, was ihre Konten sehen und bearbeiten dürfen. Ein Konto hat die Rechte aller seiner Rollen. Neue Rollen haben noch kein Recht.“'));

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
  // Abbrechen: Entwurf verwerfen, nichts speichern.
  check('AC1', 'Abbrechen verwirft: Der gespeicherte Stand von Tourteam bleibt bei zwei Rechten mit zugeordneten Touren',
    same(M.role(s, 'r-tourteam').grants, { 'sammlung.lesen': 'zugeordnet', 'sammlung.ausdruck': 'zugeordnet' }) && M.openEditor(s, 'r-tourteam').scope === 'zugeordnet');
  const kasse = M.createRole(s, 'a1', 'Kasse').role;
  const k = M.openEditor(s, kasse.id);
  M.toggle(k, 'geld.kennzahlen', true);
  check('AC1', 'Neue Rolle Kasse: ein nicht gespeicherter Haken ist nach Abbrechen und erneutem Öffnen weg',
    Object.keys(M.openEditor(s, kasse.id).grants).length === 0 && M.rightCount(M.role(s, kasse.id)) === 0);
  check('AC1', 'Die Rechteseite einer Rolle ohne Recht sagt, dass Konten nur ihr Profil sehen',
    render(s, { draft: M.openEditor(s, kasse.id) }, '#/rollen/' + kasse.id).includes('Noch kein Fachrecht. Konten sehen nur ihr Profil.'));
}

// ---------- AC2: Summe, Umfang, Entzug ----------
{
  const s = M.seed();
  check('AC2', 'Mehrfachrolle: springer@ (Annahme, Tourteam, Tour Süd) erfasst und öffnet Tour Süd, nicht Tour Nord',
    M.can(s, 'a6', 'abholungen.erfassen').ok && M.can(s, 'a6', 'sammlung.lesen', 'c2').ok && !M.can(s, 'a6', 'sammlung.lesen', 'c1').ok);
  check('AC2', 'Ohne passendes Recht gesperrt: springer@ darf keine Abholungen löschen',
    M.can(s, 'a6', 'abholungen.loeschen').reason === 'Ihrem Konto fehlt das Recht „Abholungen löschen“.');
  check('AC2', 'Größerer Umfang gewinnt: leitung@ mit Orga und Annahme liest alle Touren',
    M.effective(s, 'a5')['sammlung.lesen'].scope === 'alle' && same(M.effective(s, 'a5')['abholungen.lesen'].via, ['Orga', 'Annahme']));
  // Entzug nur einer von zwei Rollen.
  M.account(s, 'a5').roles = ['r-annahme'];
  check('AC2', 'leitung@ verliert Orga: Lesen bleibt über Annahme, Abholungsexport liefert 403',
    M.can(s, 'a5', 'abholungen.lesen').ok && M.request(s, 'a5', 'GET', '/export/registrations/csv').status === 403 &&
    M.request(s, 'a5', 'GET', '/application-users').status === 403);
  // Entzug eines Rechts bei offener Seite.
  const s2 = M.seed();
  const before = M.tourDetail(s2, 'a3', 'c1', '');
  const d = M.openEditor(s2, 'r-tourteam');
  M.toggle(d, 'sammlung.ausdruck', false);
  M.toggle(d, 'sammlung.lesen', false);
  check('AC2', 'Ein nicht gespeicherter Entzug wirkt nicht', M.tourDetail(s2, 'a3', 'c1', 'Ahorn').ok);
  const saved = M.saveRoleRights(s2, 'a1', d);
  const after = M.tourDetail(s2, 'a3', 'c1', 'Ahorn');
  check('AC2', 'Nach dem Speichern zeigt die nächste Suche in der offenen Tour „Kein Zugriff“ und keine Zeile',
    before.ok && before.rows.length === 2 && saved.ok && !after.ok && after.rows.length === 0 &&
    after.message === 'Kein Zugriff. Ihrem Konto fehlt das Recht „Sammeltouren lesen“. Bitte wenden Sie sich an die Orga.', after.message);
  check('AC2', 'Auch der PDF-Export mit bestehender Anmeldung liefert danach 403',
    M.request(s2, 'a3', 'GET', '/export/collectiontours/c1/registrations/pdf').status === 403);
  const wirkung = render(s2, { account: 'a3' }, '#/wirkung');
  check('AC2', 'Die Wirkungsansicht zeigt den gespeicherten Stand: Tour Nord für team-nord@ gesperrt',
    /<tr data-right="sammlung\.lesen"><td>Tour Nord öffnen<\/td>.*?<span class="no">Gesperrt<\/span>/.test(wirkung));
  check('AC2', 'Die Spezifikation beschreibt die Zeitgrenze mit Beispielen für Cookie, offene Seite und Entzug einer von zwei Rollen',
    spec.includes('Zeitgrenze:') && spec.includes('weiter gültigem Cookie') && spec.includes('verliert die Rolle Orga') && spec.includes('Tour Nord offen'));
}

// ---------- AC3: Oberfläche, Server, Felder ----------
{
  const s = M.seed();
  const nord = M.tourDetail(s, 'a3', 'c1', '');
  check('AC3', 'Tourteam sieht in der eigenen Tour Adresse, Name, Bäume, Kommentar, Telefon und keine E-Mail',
    same(nord.fields, ['Adresse', 'Name', 'Bäume', 'Kommentar', 'Telefon']) && nord.rows.every(r => !('mail' in r)) &&
    same(nord.rows.map(r => r.name), ['Anna Ahorn', 'Erik Eiche']));
  check('AC3', 'Die Suche nach einer E-Mail findet für das Tourteam nichts, für die Orga einen Treffer',
    M.tourDetail(s, 'a3', 'c1', 'anna@beispiel.de').rows.length === 0 && M.tourDetail(s, 'a1', 'c1', 'anna@beispiel.de').rows.length === 1);
  check('AC3', 'Tourkarten auf Start: team-nord@ nur Tour Nord, orga@ beide, annahme@ keine',
    same(M.tourCards(s, 'a3'), ['Tour Nord']) && same(M.tourCards(s, 'a1'), ['Tour Nord', 'Tour Süd']) && M.tourCards(s, 'a2').length === 0);
  const pdf = M.tourFile(s, 'a3', 'c1', 'pdf');
  check('AC3', 'PDF der eigenen Tour: 200 mit Adresse, Name, Bäume, Kommentar, ohne Telefon und E-Mail',
    pdf.status === 200 && same(pdf.columns, ['Adresse', 'Name', 'Bäume', 'Kommentar']) && !JSON.stringify(pdf.rows).includes('@'));
  check('AC3', 'CSV und Excel der eigenen Tour und das PDF der fremden Tour liefern 403 ohne Inhalt',
    ['csv', 'excel'].every(f => M.tourFile(s, 'a3', 'c1', f).status === 403 && M.tourFile(s, 'a3', 'c1', f).rows.length === 0) &&
    M.tourFile(s, 'a3', 'c2', 'pdf').status === 403);
  check('AC3', 'Adressvarianten mit Dateinamen und Abfrageparametern folgen derselben Regel',
    M.request(s, 'a3', 'GET', "/export/registrations/excel(fileName='Liste')").status === 403 &&
    M.request(s, 'a3', 'GET', "/export/streets/csv(fileName='Strassen')").status === 403 &&
    M.request(s, 'a3', 'GET', "/export/collectiontours/c1/registrations/pdf(fileName='Nord')").status === 200 &&
    M.request(s, 'a3', 'GET', '/export/collectiontours/c1/registrations/pdf?$filter=Mail ne null').status === 400 &&
    M.request(s, 'a1', 'GET', "/export/registrations/csv(fileName='Liste')?$filter=Donation gt 0").status === 200);
  check('AC3', 'Technische Adressen ohne Fachweg antworten 404, auch für die Orga',
    ['/__ssrsreport', '/ssrsproxy/http/host/80/ReportServer', '/upload/image', '/upload/single'].every(p => M.request(s, 'a1', p === '/__ssrsreport' ? 'GET' : 'POST', p).status === 404));
  check('AC3', 'Ohne Anmeldung liefert eine geschützte Adresse 401, das eigene Konto ist ohne Verwaltungsrecht lesbar, ein fremdes nicht',
    M.request(s, null, 'GET', '/export/registrations/csv').status === 401 &&
    M.request(s, 'a2', 'GET', '/odata/Identity/ApplicationUsers/a2').status === 200 &&
    M.request(s, 'a2', 'GET', '/odata/Identity/ApplicationUsers/a1').status === 403);

  const del = M.deletePickup(s, 'a2', 'p1');
  const totals = st => [st.pickups.length, st.pickups.reduce((n, p) => n + p.trees, 0), st.pickups.reduce((n, p) => n + p.amount, 0)];
  check('AC3', 'Annahme löscht direkt im Fachdienst: abgelehnt, weiter 4 Abholungen mit 6 Bäumen und 58 Euro',
    !del.ok && del.message.includes('Ihrem Konto fehlt das Recht „Abholungen löschen“.') && same(totals(s), [4, 6, 58]), JSON.stringify(totals(s)));
  const stamm = M.createRole(s, 'a1', 'Stammdaten').role;
  stamm.grants = { 'strassen.lesen': 'alle', 'strassen.pflegen': 'alle' };
  s.accounts.push({ id: 'a8', email: 'stamm@beispiel.de', roles: [stamm.id], tours: [] });
  const street = M.deleteStreet(s, 'a8', 's1');
  check('AC3', 'Straße mit Abholung ohne „Abholungen löschen“: Meldung ohne Namen, Straße und Abholung bleiben',
    !street.ok && street.message === 'Diese Straße hat 1 Abholung. Zum Löschen fehlt Ihnen das Recht „Abholungen löschen“. Nichts wurde gelöscht.' &&
    s.streets.some(x => x.id === 's1') && s.pickups.some(p => p.id === 'p1') && !street.message.includes('Anna'), street.message);
  check('AC3', 'Straße ohne Abholungen löscht das Pflegerecht allein', M.deleteStreet(s, 'a8', 's5').ok && !s.streets.some(x => x.id === 's5'));
  check('AC3', 'Jedes Inventar-Recht steht im Katalog oder ist eine Profilaktion oder ein fester Modus',
    M.ROUTES.every(r => ['angemeldet', 'offen', 'eigenes', 'entfaellt'].includes(r.mode) || M.rightById(r.mode)) &&
    M.SERVICE.every(x => x.rights.every(r => r === 'technisch' || ids.includes(r))));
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
    const sourceRoutes = [...new Set([...pages, ...routes])];
    const inventory = M.ROUTES.map(r => `${r.method} ${r.path}`);
    const missing = sourceRoutes.filter(r => !inventory.includes(r));
    const invented = M.ROUTES.filter(r => !r.note.startsWith('neu') && !sourceRoutes.includes(`${r.method} ${r.path}`)).map(r => `${r.method} ${r.path}`);
    check('AC3', `Jede Seite und Adresse des Quelltexts (${sourceRoutes.length}) steht im Inventar`, missing.length === 0, missing.join('; '));
    check('AC3', 'Das Inventar nennt nur Seiten und Adressen, die es im Quelltext gibt, außer der neuen Rechteseite', invented.length === 0, invented.join('; '));
    const service = read(join(src, 'Services', 'ApplicationDbService.cs'));
    const methods = [...new Set([...service.matchAll(/^\s*public\s+(?!class)[\w<>?,\s.]+?\s+(\w+)(?:<\w+>)?\s*\(/gm)].map(m => m[1]))];
    const names = M.SERVICE.map(x => x.name);
    check('AC3', `Jede öffentliche Methode des Fachdienstes (${methods.length}) steht mit Recht im Inventar`,
      methods.length > 30 && methods.every(n => names.includes(n)) && names.every(n => methods.includes(n)),
      methods.filter(n => !names.includes(n)).concat(names.filter(n => !methods.includes(n))).join('; '));
  }
}

// ---------- AC4: Verwaltung, Selbstvergabe, Übergang ----------
{
  const s = M.seed();
  const d = M.openEditor(s, 'r-annahme');
  M.toggle(d, 'abholungen.loeschen', true);
  const byAnnahme = M.saveRoleRights(s, 'a2', d);
  check('AC4', 'Ohne Verwaltungsrecht speichert niemand Rechte', !byAnnahme.ok && byAnnahme.errors[0] === 'Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.' &&
    !M.role(s, 'r-annahme').grants['abholungen.loeschen']);
  check('AC4', 'Ohne Verwaltungsrecht zeigt die Rollenseite „Kein Zugriff“ und keine Rollen',
    render(s, { actor: 'a2' }, '#/rollen').includes('id="denied"') && !render(s, { actor: 'a2' }, '#/rollen').includes('roles-table'));

  const pflege = M.createRole(s, 'a1', 'Kontenpflege').role;
  pflege.grants = { 'verwaltung.konten': 'alle' };
  s.accounts.push({ id: 'a9', email: 'verwalter@beispiel.de', roles: [pflege.id], tours: [] });
  const k = M.openEditor(s, 'r-annahme');
  M.toggle(k, 'abholungen.exportieren', true);
  const beyond = M.saveRoleRights(s, 'a9', k);
  check('AC4', 'Vergabe über die eigenen Rechte hinaus wird abgelehnt und speichert nichts',
    !beyond.ok && beyond.errors[0] === 'Sie können nur Rechte vergeben, die Sie selbst haben: Abholungen als Datei ausgeben.' &&
    !M.role(s, 'r-annahme').grants['abholungen.exportieren'], beyond.errors && beyond.errors[0]);
  const own = M.openEditor(s, pflege.id);
  M.toggle(own, 'abholungen.erfassen', true);
  check('AC4', 'Auch die eigene Rolle bekommt keine Rechte über die eigenen hinaus',
    !M.saveRoleRights(s, 'a9', own).ok && !M.role(s, pflege.id).grants['abholungen.erfassen']);
  const remove = M.openEditor(s, 'r-annahme');
  M.toggle(remove, 'abholungen.aendern', false);
  check('AC4', 'Entziehen geht auch ohne die entzogenen Rechte selbst zu haben', M.saveRoleRights(s, 'a9', remove).ok);

  const s2 = M.seed();
  const last = M.openEditor(s2, 'r-orga');
  M.toggle(last, 'verwaltung.konten', false);
  const lastRes = M.saveRoleRights(s2, 'a1', last);
  check('AC4', 'Das letzte Verwaltungsrecht lässt sich nicht entziehen; nichts wird gespeichert',
    !lastRes.ok && lastRes.errors[0] === 'Danach hätte kein Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.' &&
    M.rightCount(M.role(s2, 'r-orga')) === 17);

  const store = M.legacyStore();
  const snapshot = JSON.stringify(store);
  const ok = M.activate(store, M.DEFAULT_CONFIG);
  check('AC4', 'Übergang am Bestand: eingeschaltet mit der Meldung der Spezifikation',
    ok.status === 'aktiviert' && ok.message === 'Rollenrechte eingeschaltet: Orga 17 Rechte, Annahme 3 Rechte, Tourteam 2 Rechte.' && spec.includes(`„${ok.message}“`), ok.message);
  check('AC4', 'Übergang erhält Konten und Rollenzuordnungen, legt Tourteam ohne Konten an, SuperUser bekommt nichts',
    same(ok.store.accounts, JSON.parse(snapshot).accounts) && ok.store.roles.find(r => r.name === 'Tourteam').grants['sammlung.lesen'] === 'zugeordnet' &&
    !ok.store.accounts.some(a => a.roles.includes('Tourteam')) && JSON.stringify(store) === snapshot);
  ok.store.roles.find(r => r.name === 'Annahme').grants['abholungen.loeschen'] = 'alle';
  const twice = M.activate(ok.store, { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Annahme', Annahme: 'Orga', Tourteam: 'Tourteam' } });
  check('AC4', 'Zweiter Start ändert nichts, auch bei geänderter Konfiguration: Annahme 4, Orga 17 Rechte',
    twice.status === 'bereits aktiv' && twice.store === ok.store && Object.keys(ok.store.roles.find(r => r.name === 'Annahme').grants).length === 4 &&
    Object.keys(ok.store.roles.find(r => r.name === 'Orga').grants).length === 17 && spec.includes(`„${twice.message}“`), twice.message);
  const aborts = [
    ['fehlendes Konto', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'chefin@beispiel.de' }, store => store],
    ['SuperUser', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'SuperUser' }, store => store],
    ['unbestätigte E-Mail', M.DEFAULT_CONFIG, store => { store.accounts[0].confirmed = false; return store; }],
    ['ohne Passwort', M.DEFAULT_CONFIG, store => { store.accounts[0].hasPassword = false; return store; }],
    ['gesperrt', M.DEFAULT_CONFIG, store => { store.accounts[0].locked = true; return store; }],
    ['ohne Orga-Rolle', { ...M.DEFAULT_CONFIG, verwaltungskonto: 'annahme@beispiel.de' }, store => store],
    ['eine Rolle für zwei Vorlagen', { ...M.DEFAULT_CONFIG, rollen: { Orga: 'Orga', Annahme: 'Orga' } }, store => store],
    ['ohne Eintrag', null, store => store]
  ];
  aborts.forEach(([name, config, prep]) => {
    const st = prep(M.legacyStore());
    const before = JSON.stringify(st);
    const res = M.activate(st, config);
    check('AC4', `Übergang bricht ab (${name}) und schreibt nichts`,
      res.status === 'abgebrochen' && res.message.startsWith('Rollenrechte sind nicht eingeschaltet: ') && JSON.stringify(res.store) === before &&
      res.store.roles.every(r => Object.keys(r.grants).length === 0), res.message);
  });
  check('AC4', 'Die Spezifikation beschreibt Verwaltungsregeln, Übergang und Testfälle',
    ['Ihr eigenes Konto ändert ein anderes Konto mit Verwaltungsrecht.', 'Sie können nur Rechte vergeben, die Sie selbst haben: <fehlende Rechte>.',
      'Ihrem Konto fehlt das Recht „Benutzer, Rollen und Rechte verwalten“.',
      'Danach hätte kein Konto mehr das Recht „Benutzer, Rollen und Rechte verwalten“. Nichts wurde gespeichert.',
      '#### Scenario: Zweiter Start ändert nichts', '#### Scenario: Ohne gültiges Verwaltungskonto bleibt alles wie heute'].every(t => spec.includes(t)));
}

// ---------- AC7: eigenständiges HTML ----------
{
  check('AC7', 'mockup.html ist ein deutsches HTML-Dokument mit Viewport',
    html.startsWith('<!doctype html>') && html.includes('<html lang="de">') && html.includes('name="viewport"'));
  check('AC7', 'Keine fremden Quellen und kein Netzzugriff',
    !/https?:\/\//.test(html) && !/<link\b/i.test(html) && !/\bsrc\s*=/.test(html) && !/@import/.test(html) &&
    !/\b(fetch|XMLHttpRequest|WebSocket|EventSource|sendBeacon|import\()/.test(html));
  check('AC7', 'Alle Konten sind synthetisch', M.seed().accounts.every(a => a.email.endsWith('@beispiel.de')) && M.legacyStore().accounts.every(a => a.email === 'SuperUser' || a.email.endsWith('@beispiel.de')));
  const s = M.seed();
  const pagesOk = V.PAGES.every(p => render(s, {}, p.href).includes('id="page-title"'));
  check('AC7', 'Alle Entwurfsseiten rendern ohne DOM: Rollen, Wirkung, Katalog, Startbelegung, Übergang', pagesOk);
  const annahme = render(s, { account: 'a2' }, '#/wirkung');
  check('AC7', 'Wirkung für annahme@: mindestens ein erlaubter und ein gesperrter Fall',
    /Abholung erfassen<\/td>.*?<span class="ok">Erlaubt<\/span> – Erlaubt über Annahme/.test(annahme) &&
    /Abholung löschen<\/td>.*?<span class="no">Gesperrt<\/span> – Ihrem Konto fehlt das Recht „Abholungen löschen“\./.test(annahme));
  // Wirkung ändert sich nach dem Speichern.
  const d = M.openEditor(s, 'r-annahme');
  M.toggle(d, 'abholungen.loeschen', true);
  M.saveRoleRights(s, 'a1', d);
  check('AC7', 'Nach dem Speichern ist „Abholung löschen“ für annahme@ erlaubt',
    /Abholung löschen<\/td>.*?<span class="ok">Erlaubt<\/span>/.test(render(s, { account: 'a2' }, '#/wirkung')));
  const team = render(M.seed(), { account: 'a3', tour: 'c2' }, '#/wirkung');
  check('AC7', 'Tourdetail im Entwurf: Tour Süd für team-nord@ gesperrt', team.includes('<div class="denied" id="tour-detail"><p>Kein Zugriff. Diese Tour ist Ihrem Konto nicht zugeordnet.'));
  const katalog = render(M.seed(), {}, '#/katalog');
  check('AC7', 'Katalogseite zeigt jede Kennung, jede Bezeichnung und das Inventar',
    M.CATALOG.every(r => katalog.includes(`<code>${r.id}</code>`) && katalog.includes(r.label.replace(/&/g, '&amp;'))) &&
    M.ROUTES.every(r => katalog.includes(r.path.replace(/&/g, '&amp;').replace(/'/g, '&#39;'))) && M.SERVICE.every(x => katalog.includes(`<code>${x.name}</code>`)));
  const matrixPage = render(M.seed(), {}, '#/matrix');
  check('AC7', 'Startbelegungsseite zeigt jede Zelle', M.matrix().every(r => {
    const row = (matrixPage.match(new RegExp(`<tr data-right="${r.id.replace('.', '\\.')}">(.*?)</tr>`)) || [])[1] || '';
    return same([...row.matchAll(/<td>(.*?)<\/td>/g)].map(m => m[1]), r.cells);
  }));
  const ueb = render(M.seed(), { activation: M.activate(M.legacyStore(), M.DEFAULT_CONFIG) }, '#/uebergang');
  check('AC7', 'Übergangsseite zeigt das Ergebnis mit Rollen und Rechten', ueb.includes('Rollenrechte eingeschaltet: Orga 17 Rechte') && ueb.includes('<td>Tourteam</td><td class="num">2</td>'));
}

// ---------- AC8: Pakete, Szenarien, Vorschlag, Übereinstimmung ----------
{
  // Anforderungen und Szenarien je Fähigkeit aus den Deltas.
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

  check('AC8', 'work-packages.json: P1 Stufe L und P2 Stufe M nach P1, mit Pflichtfeldern',
    Array.isArray(packages) && packages.length === 2 && packages[0].id === 'P1' && packages[0].tier === 'L' && same(packages[0].dependsOn, []) &&
    packages[1].id === 'P2' && packages[1].tier === 'M' && same(packages[1].dependsOn, ['P1']) &&
    packages.every(p => ['title', 'description', 'criteria'].every(k => typeof p[k] === 'string' && p[k].length > 20) && same(p.examples, [])));
  const refs = packages.flatMap(p => p.scenarios.map(x => ({ p: p.id, ...x, key: `${x.spec} / ${x.requirement} / ${x.scenario}` })));
  check('AC8', 'Höchstens 12 Szenarien je Paket, IDs E1, E2, … je Paket',
    packages.every(p => p.scenarios.length >= 1 && p.scenarios.length <= 12 && p.scenarios.every((x, i) => x.id === `E${i + 1}`)));
  const unknown = refs.filter(r => !scenarioText(r.spec, r.requirement, r.scenario)).map(r => `${r.p} ${r.id}`);
  check('AC8', 'Jedes Paketszenario nennt Fähigkeit, Anforderung und Szenario genau wie in den Deltas', unknown.length === 0, unknown.join('; '));
  const counts = all.map(k => [k, refs.filter(r => r.key === k).length]);
  check('AC8', `Jedes der ${all.length} Szenarien gehört zu genau einem Paket`, counts.every(([, n]) => n === 1), counts.filter(([, n]) => n !== 1).map(([k, n]) => `${k}: ${n}`).join('; '));
  check('AC8', 'Pakete nennen Issue 21, Pull Request 27 und die Freigabe als Voraussetzungen, ohne fremde Paket-ID',
    packages.every(p => /Issue 21 \(Pull Request 27\)/.test(p.description) && /freigegeben/.test(p.description)) && !/#\d/.test(JSON.stringify(packages)));
  check('AC8', 'Kriterien decken AC1 bis AC6 ab', ['AC1', 'AC2', 'AC3', 'AC4', 'AC5', 'AC6'].every(a => packages.some(p => p.criteria.includes(a))));
  check('AC8', 'P1 begründet Stufe L und bleibt bis zum Einschalten ruhend',
    /Stufe L, weil/.test(packages[0].description) && /ruhend/.test(packages[0].description) && /ruhend/.test(proposal));

  // Meldungen der Szenarien stammen aus dem Entwurf.
  const sc = (cap, req, name) => (scenarioText(cap, req, name) || []).join('\n');
  const s = M.seed();
  const d = M.openEditor(s, 'r-annahme'); M.toggle(d, 'abholungen.loeschen', true);
  check('AC8', 'Speichern nennt die Meldung des Entwurfs',
    sc('rollenrechte', 'Rechte einer Rolle bearbeiten', 'Recht vergeben, speichern und erneut öffnen').includes(`„${M.saveRoleRights(s, 'a1', d).message}“`));
  const page = render(M.seed(), { draft: M.openEditor(M.seed(), 'r-annahme') }, '#/rollen/r-annahme');
  const katalogSc = sc('rollenrechte', 'Rechtekatalog', 'Rechteseite zeigt den Katalog');
  check('AC8', 'Katalogszenario nennt Konten und Sperrhinweis wie im Entwurf',
    ['Konten mit dieser Rolle: annahme@beispiel.de, leitung@beispiel.de, springer@beispiel.de.', 'Wird für „Abholungen korrigieren“ gebraucht.']
      .every(t => katalogSc.includes(t) && page.includes(t)));
  const sk = M.seed();
  const kasse = M.createRole(sk, 'a1', 'Kasse').role;
  check('AC8', 'Abbrechen nennt den Hinweis des Entwurfs für Rollen ohne Recht',
    sc('rollenrechte', 'Rechte einer Rolle bearbeiten', 'Abbrechen verwirft die Auswahl').includes('„Noch kein Fachrecht. Konten sehen nur ihr Profil.“') &&
    render(sk, { draft: M.openEditor(sk, kasse.id) }, '#/rollen/' + kasse.id).includes('Noch kein Fachrecht. Konten sehen nur ihr Profil.'));
  const s2 = M.seed();
  const t = M.openEditor(s2, 'r-tourteam'); M.toggle(t, 'sammlung.ausdruck', false); M.toggle(t, 'sammlung.lesen', false); M.saveRoleRights(s2, 'a1', t);
  check('AC8', 'Entzug bei offener Seite nennt die Ablehnung des Entwurfs',
    sc('zugriffsschutz', 'Entzug wirkt ab der nächsten Fachaktion', 'Entzug eines Rechts bei offener Seite').includes(`„${M.tourDetail(s2, 'a3', 'c1', 'Ahorn').message}“`));
  check('AC8', 'Mehrfachrolle nennt die Felder des Entwurfs für zugeordnete Touren',
    sc('zugriffsschutz', 'Rechte aus allen Rollen', 'Mehrfachrolle mit zugeordneter Tour').includes('Adresse, Name, Bäumen, Kommentar und Telefon') &&
    same(M.tourDetail(M.seed(), 'a6', 'c2', '').fields, ['Adresse', 'Name', 'Bäume', 'Kommentar', 'Telefon']) &&
    M.tourDetail(M.seed(), 'a6', 'c2', 'berta@beispiel.de').rows.length === 0 && !M.tourDetail(M.seed(), 'a6', 'c1', '').ok);
  const s3 = M.seed();
  s3.roles.push({ id: 'r-st', name: 'Stammdaten', grants: { 'strassen.lesen': 'alle', 'strassen.pflegen': 'alle' } });
  s3.accounts.push({ id: 'a8', email: 'stamm@beispiel.de', roles: ['r-st'], tours: [] });
  const msg8 = M.deleteStreet(s3, 'a8', 's1').message;
  check('AC8', 'Löschen mit Folgen nennt die Meldung des Entwurfs',
    sc('zugriffsschutz', 'Löschen mit Folgen', 'Straße mit Abholung ohne Löschrecht für Abholungen').includes(`„${msg8}“`));
  check('AC8', 'Abgewiesenes Löschen nennt die Meldung und den Bestand des Entwurfs',
    sc('zugriffsschutz', 'Serverprüfung bei jedem Zugriff', 'Abgewiesenes Löschen ändert nichts').includes('„Ihrem Konto fehlt das Recht „Abholungen löschen“.“') &&
    sc('zugriffsschutz', 'Serverprüfung bei jedem Zugriff', 'Abgewiesenes Löschen ändert nichts').includes('vier Abholungen mit 6 Bäumen und 58 Euro'));
  check('AC8', 'Vergabe über die eigenen Rechte nennt die fehlenden Rechte von Annahme in Katalogreihenfolge',
    sc('rollenrechte', 'Verwaltung ohne Selbstvergabe', 'Vergabe über die eigenen Rechte hinaus')
      .includes(`„Sie können nur Rechte vergeben, die Sie selbst haben: ${Object.keys(M.TEMPLATES[1].grants).map(label).join(', ')}.“`));
  const s4 = M.seed(); const o = M.openEditor(s4, 'r-orga'); M.toggle(o, 'verwaltung.konten', false);
  check('AC8', 'Letztes Verwaltungsrecht nennt die Meldung des Entwurfs',
    sc('rollenrechte', 'Verwaltung ohne Selbstvergabe', 'Letztes Verwaltungsrecht bleibt').includes(`„${M.saveRoleRights(s4, 'a1', o).errors[0]}“`));
  check('AC8', 'Einschalten nennt die Meldung des Übergangs',
    sc('rollenrechte', 'Startbelegung', 'Einschalten schreibt die Startbelegung').includes(`„${M.activate(M.legacyStore(), M.DEFAULT_CONFIG).message}“`));
  check('AC8', 'Abbruch nennt die Meldung des Entwurfs für SuperUser',
    sc('rollenrechte', 'Übergang für bestehende Installationen', 'Ohne gültiges Verwaltungskonto bleibt alles wie heute')
      .includes(`„${M.activate(M.legacyStore(), { ...M.DEFAULT_CONFIG, verwaltungskonto: 'SuperUser' }).message}“`));
  check('AC8', 'Profilszenario nennt den Hinweis ohne Fachrechte und die drei Profilaktionen',
    sc('rollenrechte', 'Eigenes Profil ohne Fachrolle', 'Konto ohne Rolle sieht nur das eigene Profil').includes('„Ihr Konto hat noch keine Fachrechte. Bitte wenden Sie sich an die Orga.“') &&
    M.PROFILE_RIGHTS.every(r => sc('rollenrechte', 'Eigenes Profil ohne Fachrolle', 'Konto ohne Rolle sieht nur das eigene Profil').includes(`„${r.label}“`)));
  check('AC8', 'Direkte Dateiadressen: Ergebnisse der Szenarios stimmen mit dem Entwurf',
    M.request(M.seed(), 'a3', 'GET', "/export/collectiontours/c1/registrations/pdf(fileName='Nord')").status === 200 &&
    ['csv', 'excel'].every(f => M.tourFile(M.seed(), 'a3', 'c1', f).status === 403) && M.tourFile(M.seed(), 'a3', 'c2', 'pdf').status === 403 &&
    M.request(M.seed(), 'a3', 'GET', '/export/registrations/csv').status === 403 &&
    M.request(M.seed(), 'a3', 'GET', "/export/streets/csv(fileName='Strassen')").status === 403 &&
    M.request(M.seed(), 'a3', 'GET', '/export/collectiontours/c1/registrations/pdf?$filter=Mail ne null').status === 400 &&
    sc('zugriffsschutz', 'Serverprüfung bei jedem Zugriff', 'Direkte Dateiadressen für das Tourteam').includes('liefert 400'));
  const mails = [...JSON.stringify(packages).concat(Object.values(deltas).join('\n')).matchAll(/[\w.-]+@[\w-]+(?:\.[\w-]+)+/g)].map(m => m[0]);
  check('AC8', 'Alle Konten in Paketen und Szenarien sind synthetisch', mails.length > 0 && mails.every(m => m.endsWith('@beispiel.de')), mails.filter(m => !m.endsWith('@beispiel.de')).join());

  // Vorschlag für den Owner.
  const words = x => x.split(/\s+/).filter(Boolean).length;
  const sections = [...proposal.matchAll(/^## (.+)$/gm)].map(m => m[1]);
  const short = (proposal.split('## Kurz gesagt')[1] || '').split(/\n## /)[0];
  check('AC8', 'proposal.md beginnt mit „Kurz gesagt“, höchstens 300 Wörter, ohne Kennungen, Tabellen und Backticks',
    proposal.startsWith('## Kurz gesagt\n') && words(short) <= 300 && !/[`|]/.test(short) && !/\b[a-z]+\.[a-z]+\b/.test(short), `${words(short)} Wörter`);
  check('AC8', 'proposal.md hat höchstens 3000 Wörter', words(proposal) <= 3000, `${words(proposal)} Wörter`);
  check('AC8', 'proposal.md hat die geforderten Abschnitte',
    same(sections.slice(0, 6), ['Kurz gesagt', 'Ziel und Nutzer', 'Umfang und Abgrenzung', 'Ablauf', 'Entscheidungen', 'Arbeitspakete']));
  const blocks = [proposal, ...Object.values(deltas)].flatMap(x => [...x.matchAll(/```(\w*)\n([\s\S]*?)```/g)]);
  check('AC8', 'Höchstens drei Diagramme als Text, je höchstens 72 Zeichen und 30 Zeilen',
    blocks.length <= 3 && blocks.every(b => b[1] === 'text' && b[2].split('\n').length <= 31 && b[2].split('\n').every(l => [...l].length <= 72)));
}

console.log(failed ? `\n${failed} Prüfung(en) fehlgeschlagen.` : '\nAlle Prüfungen bestanden.');
process.exit(failed ? 1 : 0);
