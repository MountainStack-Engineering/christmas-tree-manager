// Browserfreie Prüfung des Entwurfs zu Issue 14.
// Aufruf aus dem Wurzelverzeichnis: node openspec/changes/archive/2026-12-09-issue-14-neugestaltung/mockup-check.mjs
// Lädt die Skripte "ctm-model" und "ctm-view" aus mockup.html ohne DOM,
// spielt die synthetischen Abläufe durch und prüft Dateien, Navigation und Markup.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import vm from 'node:vm';

const dir = dirname(fileURLToPath(import.meta.url));
const html = readFileSync(join(dir, 'mockup.html'), 'utf8');
const spec = readFileSync(join(dir, 'proposal.md'), 'utf8');
const packagesText = readFileSync(join(dir, 'work-packages.json'), 'utf8');

let failed = 0;
function check(id, text, ok, detail) {
  if (ok) console.log(`PASS ${id} ${text}`);
  else { failed++; console.log(`FAIL ${id} ${text}${detail ? ' :: ' + detail : ''}`); }
}

function script(id) {
  const m = html.match(new RegExp(`<script id="${id}">([\\s\\S]*?)</script>`));
  if (!m) throw new Error(`Skript ${id} fehlt in mockup.html`);
  return m[1];
}

// Ohne window und document: scheitert, sobald Modell oder Ansicht den DOM brauchen.
const ctx = vm.createContext({ console });
vm.runInContext(script('ctm-model'), ctx, { filename: 'ctm-model' });
vm.runInContext(script('ctm-view'), ctx, { filename: 'ctm-view' });
const M = ctx.CTM;
const V = ctx.CTMView;
check('AC2', 'Modell und Ansicht laufen ohne Browser', !!M && !!V);

const fresh = (kind = 'beispiel') => { const s = M.seed(kind); s.currentUser = 'orga@beispiel.de'; return s; };
const valid = { date: '2026-12-12', pointId: 'p1', name: 'Erika Beispiel', streetId: 's1', housenumber: '7', postfix: 'b', trees: '2', amount: '20', phone: '', mail: '', comment: '' };
const addrs = (s, tourId) => M.collectionTourDetail(s, tourId).rows.map(r => r.address);

// ---------- AC2: Erfassung, Fehler, Speichern, Wiederfinden ----------
{
  const s = fresh();
  const all = M.saveRegistration(s, {}, null);
  const expected = {
    date: 'Bitte Anmeldedatum angeben.', pointId: 'Bitte Annahmestelle auswählen.', name: 'Bitte Namen angeben.',
    streetId: 'Bitte Straße auswählen.', housenumber: 'Bitte Hausnummer angeben.', trees: 'Bitte Anzahl der Bäume angeben.', amount: 'Bitte Betrag angeben.'
  };
  check('AC2-S1', 'Leeres Formular zeigt die sieben deutschen Feldmeldungen aus dem Pilot',
    !all.ok && JSON.stringify(all.errors) === JSON.stringify(expected), JSON.stringify(all.errors));

  const noStreet = M.saveRegistration(s, { ...valid, streetId: '' }, null);
  check('AC2-S2', 'Fehlende Straße: Meldung am Feld, übrige Eingaben bleiben, nichts gespeichert',
    !noStreet.ok && Object.keys(noStreet.errors).join() === 'streetId' && noStreet.errors.streetId === 'Bitte Straße auswählen.' &&
    noStreet.input.name === 'Erika Beispiel' && noStreet.input.housenumber === '7' && noStreet.input.postfix === 'b' && noStreet.input.trees === '2' &&
    s.registrations.length === 4);

  const noHouse = M.saveRegistration(s, { ...valid, housenumber: '' }, null);
  check('AC2-S3', 'Fehlende Hausnummer: nur diese Meldung, nichts gespeichert',
    !noHouse.ok && Object.keys(noHouse.errors).join() === 'housenumber' && noHouse.errors.housenumber === 'Bitte Hausnummer angeben.' && s.registrations.length === 4);

  const ok = M.saveRegistration(s, valid, null);
  check('AC2-S4', 'Gültige Abholung wird gespeichert und nennt ihre Tour',
    ok.ok && s.registrations.length === 5 && ok.tour.id === 'c1' && ok.message === 'Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.', ok.message);
  const nord = addrs(s, 'c1');
  check('AC2-S5', 'Tour Nord zeigt die Abholung genau einmal in Fahrreihenfolge',
    JSON.stringify(nord) === JSON.stringify(['Ahornweg 3', 'Ahornweg 7b', 'Eichenstraße 12']), JSON.stringify(nord));
  check('AC2-S6', 'Tour Süd zeigt die Abholung nicht', !addrs(s, 'c2').includes('Ahornweg 7b'));

  const next = M.nextEntry(valid);
  const emptyRest = v => ['name', 'streetId', 'housenumber', 'postfix', 'phone', 'mail', 'comment'].every(k => v[k] === '');
  check('AC2-S7', 'Speichern & neu übernimmt Datum und Annahmestelle, Anzahl Bäume steht wieder auf 1 und Betrag auf 3 €, alles andere ist leer',
    next.date === '2026-12-12' && next.pointId === 'p1' && emptyRest(next) && next.trees === '1' && M.parseAmount(next.amount) === 3, JSON.stringify(next));

  // Vorbelegung beim Öffnen, auf einem eigenen Bestand: Die Prüfungen darunter behalten ihren Stand.
  const sOpen = fresh();
  const opened = M.newRegistrationDefaults(sOpen);
  check('AC2-S7a', 'Beim Öffnen sind Anzahl Bäume mit 1 und Betrag mit 3 € vorbelegt, dieselben Startwerte wie im Folgeformular; alles andere außer Datum und Annahmestelle ist leer',
    opened.trees === '1' && M.parseAmount(opened.amount) === 3 && opened.trees === next.trees && opened.amount === next.amount &&
    opened.date === sOpen.today && opened.pointId === 'p1' && emptyRest(opened), JSON.stringify(opened));
  const openedHtml = V.page({ state: sOpen, route: M.resolveRoute('#/abholungen/neu'), ui: {} });
  const shown = name => (openedHtml.match(new RegExp(`<input id="f-${name}"[^>]*\\svalue="([^"]*)"`)) || [])[1];
  check('AC2-S7b', 'Das frisch geöffnete Formular zeigt die Startwerte in „Anzahl Bäume“ und „Betrag in Euro“',
    shown('trees') === opened.trees && shown('amount') === opened.amount, `Bäume=${shown('trees')}, Betrag=${shown('amount')}`);
  const emptied = M.saveRegistration(sOpen, { ...opened, name: 'Lars Leerfeld', streetId: 's3', housenumber: '6', trees: '', amount: '' }, null);
  check('AC2-S7c', 'Beide vorbelegten Felder geleert: Meldungen für Anzahl Bäume und Betrag, nichts gespeichert',
    !emptied.ok && Object.keys(emptied.errors).join() === 'trees,amount' && emptied.errors.trees === 'Bitte Anzahl der Bäume angeben.' &&
    emptied.errors.amount === 'Bitte Betrag angeben.' && sOpen.registrations.length === 4, JSON.stringify(emptied.errors));
  const untouched = M.saveRegistration(sOpen, { ...opened, name: 'Tina Tastatur', streetId: 's3', housenumber: '5', trees: '4' }, null);
  check('AC2-S7d', 'Nur die Baumzahl geändert: gespeichert mit 4 Bäumen und dem unberührten Betrag 3 €; der Betrag rechnet nicht mit',
    untouched.ok && untouched.registration.trees === 4 && untouched.registration.amount === 3 && sOpen.registrations.length === 5,
    JSON.stringify(untouched.registration || untouched.errors));

  const hits = q => M.searchRegistrations(s, { q }).map(r => r.name);
  check('AC2-S8', 'Suche findet nach Name und nach Straße mit Hausnummer',
    JSON.stringify(hits('erika')) === '["Erika Beispiel"]' && JSON.stringify(hits('Ahornweg 7')) === '["Erika Beispiel"]', JSON.stringify([hits('erika'), hits('Ahornweg 7')]));
  check('AC2-S9', 'Suche ohne Treffer liefert eine leere Liste', hits('Zypressenhain').length === 0);
  check('AC2-S10', 'Filter nach Tour liefert nur Abholungen dieser Tour',
    M.searchRegistrations(s, { tourId: 'c2' }).every(r => M.tourForStreet(s, r.streetId).id === 'c2') && M.searchRegistrations(s, { tourId: 'c2' }).length === 2);

  const moved = M.saveRegistration(s, { ...M.registrationInput(ok.registration), streetId: 's3' }, ok.registration.id);
  check('AC2-S11', 'Korrektur der Straße verschiebt die Abholung auf die Tour der neuen Straße',
    moved.ok && moved.message === 'Änderung gespeichert: Erika Beispiel, Birkenallee 7b. Sie steht jetzt auf Tour Süd statt auf Tour Nord.' &&
    !addrs(s, 'c1').includes('Ahornweg 7b') && addrs(s, 'c2').includes('Birkenallee 7b') && s.registrations.length === 5, moved.message);

  const linden = M.saveRegistration(s, { ...valid, name: 'Otto Ohnetour', streetId: 's5', housenumber: '4', postfix: '' }, null);
  check('AC2-S12', 'Straße ohne Sammeltour: gespeichert mit Warnung, auf keiner Tour',
    linden.ok && linden.kind === 'warn' && linden.tour === null && /gehört noch zu keiner Sammeltour/.test(linden.message) &&
    !addrs(s, 'c1').concat(addrs(s, 'c2')).includes('Lindenstraße 4'));

  const del = M.deleteRegistration(s, linden.registration.id);
  check('AC2-S13', 'Löschen entfernt die Abholung', del.ok && !s.registrations.some(r => r.name === 'Otto Ohnetour'));

  const bad = M.validateRegistration(s, { ...valid, housenumber: '7b', amount: 'zwanzig' });
  check('AC2-S14', 'Hausnummer mit Buchstaben und Betrag ohne Zahl werden erklärt',
    /Zusatz/.test(bad.errors.housenumber) && /12,50/.test(bad.errors.amount));
}

// ---------- AC2: Tourdetail, Export, Start ----------
{
  const s = fresh();
  M.saveRegistration(s, { ...valid, comment: 'Baum steht links, "hinter" dem Zaun' }, null);
  const x = M.exportFile(s, 'sammeltour', { id: 'c1' }, 'csv');
  const lines = x.csv.split('\r\n');
  check('AC2-S15', 'Export der Tour Nord folgt der Tour: heutige Spalten, gleiche Zeilen, gleiche Reihenfolge',
    x.ok && x.fileName === 'sammeltour-tour-nord.csv' && lines[0] === 'Id,Address,Customer,TreeCount,Comment,Phone,Mail' &&
    JSON.stringify(x.rows.map(r => r[1])) === JSON.stringify(M.collectionTourDetail(s, 'c1').rows.map(r => r.exportAddress)) && x.count === 3, lines[0]);
  check('AC2-S16', 'CSV maskiert Komma und Anführungszeichen im Kommentar',
    /^a\d+,Musterstadt \| Ahornweg 7b,Erika Beispiel,2,"Baum steht links, ""hinter"" dem Zaun",,$/.test(lines[2]), lines[2]);
  const sued = M.exportFile(s, 'sammeltour', { id: 'c2' }, 'pdf');
  check('AC2-S17', 'Ausdruck der Tour Süd: eigener Kopf, ohne die Abholung aus Nord, ohne Telefon und E-Mail',
    sued.ok && sued.fileName === 'sammeltour-tour-sued.pdf' && sued.pdf.heading === 'Sammeltour: Tour Süd' &&
    !JSON.stringify(sued.pdf).includes('Erika Beispiel') && JSON.stringify(sued.pdf.columns) === '["Adresse","Name","Bäume","Kommentar"]' && !JSON.stringify(sued.pdf).includes('0151'));
  check('AC2-S18', 'Abholungsliste exportiert nur die gefilterte Auswahl in der Sortierung der Liste',
    M.exportFile(s, 'abholungen', { q: 'erika' }, 'xlsx').count === 1 && M.exportFile(s, 'abholungen', {}, 'csv').count === 5 &&
    JSON.stringify(M.exportFile(s, 'abholungen', { sort: 'name' }, 'csv').rows.map(r => r[4])) === JSON.stringify(M.searchRegistrations(s, { sort: 'name' }).map(r => r.name)));
  check('AC2-S19', 'Formate je Ansicht wie heute; Excel im Zetteltourdetail angeboten',
    !M.exportFile(s, 'abholungen', {}, 'pdf').ok && M.exportFile(s, 'zetteltour', { id: 'd1' }, 'xlsx').ok);

  const d = M.dashboard(fresh());
  check('AC2-S20', 'Start: Einnahmen und Spenden mit der heutigen Berechnung',
    d.trees === 6 && d.income === 58 && d.donations === 40 && M.formatEuro(d.income) === '58,00 €' && M.formatEuro(d.donations) === '40,00 €');
  const d2 = M.dashboard(s);
  check('AC2-S21', 'Start nach einer neuen Abholung mit 2 Bäumen und 20 €', d2.trees === 8 && d2.income === 78 && d2.donations === 54);
  check('AC2-S22', 'Start zählt Straßen ohne Sammel- und ohne Zetteltour', d.streetsWithoutCollectionTour === 1 && d.streetsWithoutDistributionTour === 1);

  const z = M.distributionTourDetail(s, 'd1');
  check('AC2-S23', 'Zetteltour West: drei Straßen, 100 Zettel', z.count === 3 && z.forms === 100);
}

// ---------- AC2: leere Zustände ----------
{
  const s = fresh('saisonstart');
  const ctxOf = hash => ({ state: s, route: M.resolveRoute(hash), ui: {} });
  check('AC2-S24', 'Saisonstart: keine Abholungen, Touren leer, Kennzahlen null',
    s.registrations.length === 0 && M.collectionTourDetail(s, 'c1').count === 0 && M.dashboard(s).income === 0);
  check('AC2-S25', 'Leere Abholungsliste zeigt einen nächsten Schritt', V.page(ctxOf('#/abholungen')).includes('Noch keine Abholungen erfasst') && V.page(ctxOf('#/abholungen')).includes('href="#/abholungen/neu"'));
  check('AC2-S26', 'Leere Tour erklärt, warum sie leer ist', V.page(ctxOf('#/touren/sammlung/c1')).includes('Auf dieser Tour gibt es noch keine Abholungen'));
  const s2 = fresh();
  check('AC2-S27', 'Suche ohne Treffer zeigt „Keine Abholung gefunden“ mit Zurücksetzen',
    V.page({ state: s2, route: M.resolveRoute('#/abholungen?q=Zypressenhain'), ui: {} }).includes('Keine Abholung gefunden'));
  const exp = V.exportDialog({ state: s }, 'sammeltour', { id: 'c1' }, 'csv');
  check('AC2-S28', 'Export einer leeren Tour sagt, dass nur Spaltenköpfe kommen', exp.includes('nur die Spaltenköpfe'));
  const s3 = fresh();
  const failedSave = M.saveRegistration(s3, { ...valid, streetId: '' }, null);
  const formHtml = V.page({ state: s3, route: M.resolveRoute('#/abholungen/neu'), ui: { form: { path: '/abholungen/neu', values: { ...valid, streetId: '' }, errors: failedSave.errors } } });
  check('AC2-S29', 'Formular nach Fehler: Meldung am Feld, Name bleibt stehen, Zusammenfassung als Alarm',
    /id="f-streetId"[^>]*aria-describedby="f-streetId-err" aria-invalid="true"/.test(formHtml) && formHtml.includes('<p class="err" id="f-streetId-err">Bitte Straße auswählen.</p>') &&
    formHtml.includes('value="Erika Beispiel"') && formHtml.includes('role="alert"'));
  const okHtml = V.page({ state: s3, route: M.resolveRoute('#/abholungen'), ui: { flash: { text: 'Abholung gespeichert: Erika Beispiel, Ahornweg 7b. Sie steht auf Tour Nord.', kind: 'ok' } } });
  check('AC2-S30', 'Erfolgsmeldung steht in der Statusausgabe', /role="status" aria-live="polite"><div class="flash ok">[\s\S]*Abholung gespeichert/.test(okHtml));
}

// ---------- Konto (Teil des Gesamtentwurfs) ----------
{
  const s = M.seed('beispiel');
  check('AC4-K1', 'Anmeldung: falsches Passwort zeigt Meldung, richtiges meldet an',
    M.login(s, { email: 'orga@beispiel.de', password: 'falsch' }).errors._form === 'E-Mail oder Passwort stimmt nicht.' &&
    M.login(s, { email: 'orga@beispiel.de', password: 'geheim' }).ok && s.currentUser === 'orga@beispiel.de');
  check('AC4-K2', 'Passwort ändern: Wiederholung muss passen', M.changePassword(s, { old: 'a', next: 'b', confirm: 'c' }).errors.confirm === 'Die Passwörter stimmen nicht überein.');
  check('AC4-K3', 'Geschützte Seite ohne Anmeldung ist nicht öffentlich, Anmeldung schon',
    !M.resolveRoute('#/abholungen').public && M.resolveRoute('#/login').public);
}

// ---------- AC1: Informationsarchitektur und Einstiege ----------
const packages = JSON.parse(packagesText);
const pkgIds = packages.map(p => p.id);
{
  const want = ['erfassung', 'suche', 'korrektur', 'tour', 'ausgabe'];
  check('AC1-N1', 'Einstiege für Erfassung, Suche, Korrektur, Tourarbeit und Ausgabe sind festgelegt',
    want.every(t => M.TASKS.some(x => x.id === t)));
  for (const t of M.TASKS) {
    const r = M.resolveRoute(t.route);
    check('AC1-N2', `Einstieg „${t.label}“ führt zur Ansicht ${t.screen}`, r.screen === t.screen, r.screen);
  }
  const s = fresh();
  const start = V.page({ state: s, route: M.resolveRoute('#/start'), ui: {} });
  check('AC1-N3', 'Start verlinkt Erfassung, Suche und Touren', ['#/abholungen/neu', '#/abholungen', '#/touren/sammlung', '#/touren/sammlung/c1'].every(h => start.includes(`href="${h}"`)));
  const list = V.page({ state: s, route: M.resolveRoute('#/abholungen'), ui: {} });
  check('AC1-N4', 'Liste führt jede Abholung zur Korrektur', s.registrations.every(r => list.includes(`href="#/abholungen/${r.id}"`)));
  const detail = V.page({ state: s, route: M.resolveRoute('#/touren/sammlung/c1'), ui: {} });
  check('AC1-N5', 'Tourdetail hat Export und Korrektur', detail.includes('data-action="export" data-view="sammeltour"') && detail.includes('href="#/abholungen/a1"'));
  check('AC1-N6', 'Abholung bearbeiten führt zurück zur Tour', V.page({ state: s, route: M.resolveRoute('#/abholungen/a1'), ui: {} }).includes('href="#/touren/sammlung/c1"'));

  for (const a of M.AREAS) {
    check('AC1-M1', `Bereich „${a.name}“ ist erreichbar und einem Paket zugeordnet`,
      M.resolveRoute(a.route).screen !== 'notFound' && pkgIds.includes(a.pkg) && !!(a.entry && a.action && a.result && a.back));
    check('AC1-M2', `Bereich „${a.name}“ steht in der Spezifikation`, spec.includes(a.name));
  }
  for (const r of M.ROUTES) if (r.pkg) check('AC1-M3', `Route ${r.path} gehört zu einem Paket`, pkgIds.includes(r.pkg));
}

// ---------- AC3: Markup jeder Ansicht ----------
{
  const s = fresh();
  const hashes = ['#/login', '#/passwort-vergessen', '#/registrieren', '#/start', '#/abholungen', '#/abholungen?q=ahorn', '#/abholungen/neu', '#/abholungen/a2',
    '#/touren/sammlung', '#/touren/sammlung/neu', '#/touren/sammlung/c1', '#/touren/sammlung/c1/bearbeiten', '#/touren/zettel', '#/touren/zettel/neu',
    '#/touren/zettel/d1', '#/touren/zettel/d1/bearbeiten', '#/stammdaten/strassen', '#/stammdaten/strassen?filter=ohne-sammlung', '#/stammdaten/strassen/neu',
    '#/stammdaten/strassen/s1', '#/stammdaten/annahmestellen', '#/stammdaten/annahmestellen/neu', '#/stammdaten/annahmestellen/p1', '#/konto/profil',
    '#/verwaltung/benutzer', '#/verwaltung/benutzer/neu', '#/verwaltung/benutzer/u1', '#/verwaltung/rollen', '#/mehr', '#/entwurf'];
  const exportViews = Object.keys(M.EXPORTS);
  const pages = hashes.map(h => [h, V.page({ state: s, route: M.resolveRoute(h), ui: {} })])
    .concat(exportViews.map(v => ['Export ' + v, V.exportDialog({ state: s }, v, v.endsWith('tour') ? { id: v === 'zetteltour' ? 'd1' : 'c1' } : {}, M.EXPORTS[v].formats[0])]));
  const problems = [];
  for (const [h, p] of pages) {
    const isPage = !h.startsWith('Export');
    if (isPage && M.resolveRoute(h).screen === 'notFound') problems.push(`${h}: keine Ansicht`);
    if (isPage && (p.match(/<h1[\s>]/g) || []).length !== 1) problems.push(`${h}: nicht genau eine Überschrift h1`);
    if (isPage && !/role="status"/.test(p)) problems.push(`${h}: keine Statusausgabe`);
    const ids = [...p.matchAll(/\sid="([^"]+)"/g)].map(m => m[1]);
    const dup = ids.filter((x, i) => ids.indexOf(x) !== i);
    if (dup.length) problems.push(`${h}: doppelte id ${dup[0]}`);
    for (const m of p.matchAll(/<(input|select|textarea)\b([^>]*)>/g)) {
      const id = (m[2].match(/\sid="([^"]+)"/) || [])[1];
      if (!id) { problems.push(`${h}: Feld ohne id`); continue; }
      if (!p.includes(`<label for="${id}"`) && !p.includes(`for="${id}"`) && !/aria-label=/.test(m[2])) problems.push(`${h}: Feld ${id} ohne Beschriftung`);
      const desc = (m[2].match(/aria-describedby="([^"]+)"/) || [])[1];
      if (desc) for (const d of desc.split(' ')) if (!ids.includes(d)) problems.push(`${h}: ${id} verweist auf fehlendes ${d}`);
    }
    for (const m of p.matchAll(/<button\b([^>]*)>([\s\S]*?)<\/button>/g)) {
      const text = m[2].replace(/<svg[\s\S]*?<\/svg>/g, '').replace(/<[^>]+>/g, '').trim();
      if (!text && !/aria-label="[^"]+"/.test(m[1])) problems.push(`${h}: Schaltfläche ohne Beschriftung`);
    }
    for (const m of p.matchAll(/href="(#\/[^"]*)"/g)) {
      if (M.resolveRoute(m[1].replace(/&amp;/g, '&')).screen === 'notFound') problems.push(`${h}: Link ${m[1]} führt ins Leere`);
    }
  }
  check('AC3-A1', `${pages.length} Ansichten: eine h1, Statusausgabe, beschriftete und verknüpfte Felder, beschriftete Schaltflächen, gültige Links`,
    problems.length === 0, problems.slice(0, 8).join(' | '));

  const css = (html.match(/<style>([\s\S]*?)<\/style>/) || [])[1] || '';
  check('AC3-C1', 'Sichtbarer Fokus für Tastatur', /:focus-visible\s*\{[^}]*outline:\s*3px solid/.test(css));
  check('AC3-C2', 'Eigenes Layout für schmale Flächen (Smartphone)', /@container app \(max-width: 820px\)/.test(css) && /\.tabbar\s*\{[^}]*display:\s*grid/.test(css) && /\.sidebar\s*\{\s*display:\s*none/.test(css));
  check('AC3-C3', 'Mindestgröße 44 px für Menü und Felder', /\.btn\s*\{[^}]*min-height:\s*44px/.test(css) && /\.nav-link\s*\{[^}]*min-height:\s*44px/.test(css) && /\.field input, \.field select, \.field textarea\s*\{[^}]*min-height:\s*44px/.test(css));
  // Jede tatsächlich verwendete Klassenkombination einer Schaltfläche: keine Regel darf sie unter 44 px setzen.
  const rules = [...css.matchAll(/([^{}]+)\{([^{}]*)\}/g)].map(m => ({ sel: m[1].trim(), body: m[2] }));
  const used = new Set();
  for (const [, p] of pages) for (const m of p.matchAll(/class="([^"]*\bbtn\b[^"]*)"/g)) used.add(m[1].split(/\s+/).sort().join(' '));
  const small = [];
  for (const combo of used) {
    const cls = combo.split(' ');
    let min = 0;
    for (const r of rules) {
      for (const sel of r.sel.split(',')) {
        const last = sel.trim().split(/\s+|>/).pop();
        const parts = (last.match(/\.[\w-]+/g) || []).map(x => x.slice(1));
        if (!parts.length || !parts.includes('btn') || last.replace(/\.[\w-]+/g, '') !== '' || !parts.every(c => cls.includes(c))) continue;
        const mh = r.body.match(/(?:^|;)\s*(?:min-)?height:\s*(\d+)px/);
        if (mh && +mh[1] < 44) small.push(`${combo}: ${sel.trim()} ${mh[1]}px`);
        if (mh) min = Math.max(min, +mh[1]);
      }
    }
    if (min < 44) small.push(`${combo}: keine Mindesthöhe 44px`);
  }
  check('AC3-C5', `Alle ${used.size} verwendeten Schaltflächen-Klassen (z. B. „btn small ghost“) sind mindestens 44 px hoch`, small.length === 0 && used.has('btn ghost small'), small.slice(0, 5).join(' | '));
  check('AC3-C4', 'Tabellen werden auf dem Smartphone zu Karten', /table\.rt thead \{ display: none; \}/.test(css) && /td\[data-label\]::before/.test(css));
  check('AC3-K1', 'Strg+Enter speichert, Esc über nativen Dialog, Fokus kehrt zurück',
    /e\.key === 'Enter' && \(e\.ctrlKey \|\| e\.metaKey\)/.test(html) && /showModal\(\)/.test(html) && /dlgReturn\.focus\(\)/.test(html));
  check('AC3-K2', 'Formulare ohne Browserprüfung, damit die deutschen Meldungen erscheinen', !/<form(?![^>]*novalidate)[^>]*data-form/.test(html));
}

// ---------- AC4: Paketbeispiele zitieren, was der Entwurf tatsächlich tut ----------
{
  const ex = (p, e) => packages.find(x => x.id === p).examples.find(x => x.id === e);
  const says = (p, e, text, part = 'then') => check(`AC4-B ${p}-${e}`, `Beispiel ${p} ${e} nennt „${String(text).slice(0, 60)}${String(text).length > 60 ? '…' : ''}“`, (ex(p, e) || {})[part]?.includes(text), text);
  const hdr = (v, prm, f) => M.exportFile(fresh(), v, prm, f).csv.split('\r\n')[0];

  let s = fresh('saisonstart');
  says('P1', 'E1', M.saveRegistration(s, valid, null).message);
  says('P1', 'E5', M.saveRegistration(s, { ...valid, name: 'Otto Ohnetour', streetId: 's5', housenumber: '4', postfix: '', trees: '1', amount: '10' }, null).message);
  const jonasNext = M.nextEntry({ ...valid, name: 'Jonas Muster', streetId: 's2', housenumber: '12', postfix: '', trees: '2', amount: '10' });
  check('AC4-B P1-E4', 'Beispiel P1 E4 nennt die Startwerte des Folgeformulars: Anzahl Bäume 1 und Betrag 3',
    ex('P1', 'E4').then.includes(`Anzahl Bäume steht auf ${jonasNext.trees} und Betrag auf ${M.parseAmount(jonasNext.amount)}`) &&
    ex('P1', 'E4').then.includes('Name, Straße und Hausnummer sind leer') && !ex('P1', 'E4').then.includes('Betrag sind leer') &&
    jonasNext.date === '2026-12-12' && jonasNext.pointId === 'p1' && jonasNext.name === '' && jonasNext.streetId === '' && jonasNext.housenumber === '', ex('P1', 'E4').then);
  s = fresh();
  const erika = M.saveRegistration(s, valid, null).registration;
  says('P1', 'E8', M.saveRegistration(s, { ...M.registrationInput(erika), streetId: 's3' }, erika.id).message);
  s = fresh();
  says('P1', 'E9', M.deleteQuestion(s, 'registration', 'a1').text);
  says('P1', 'E9', M.deleteRegistration(s, 'a1').message);
  says('P1', 'E11', hdr('abholungen', {}, 'csv'));
  const p1e11 = M.exportFile(fresh(), 'abholungen', { tourId: 'c1', sort: 'name' }, 'csv').rows.map(r => r[4]).join(',');
  check('AC4-B P1-E11', 'Export Tour Nord nach Name: Jonas Muster vor Lea Probe', p1e11 === 'Jonas Muster,Lea Probe', p1e11);
  const p1e12 = M.exportFile(fresh(), 'abholungen', {}, 'xlsx').rows.map(r => r[4]);
  check('AC4-B P1-E12', 'Excel ohne Filter: neueste zuerst', ex('P1', 'E12').then.includes(p1e12.join(', ')), p1e12.join(', '));

  s = fresh();
  const west = M.saveTour(s, 'sammlung', { name: 'Tour West', teamLeader: 'Iris Leitung', driver: 'Uwe Fahrer', vehicle: 'Transporter 3', staff: 'Jan Helfer' }, null);
  says('P2', 'E1', west.message);
  says('P2', 'E1', M.collectionTourSummaries(s).map(t => t.tour.name).join(', '));
  says('P2', 'E6', M.deleteQuestion(fresh(), 'sammlung', 'c2').text);
  check('AC4-B P2-E6', 'Tour mit Straßen: kein Löschknopf, Löschen scheitert', M.deleteQuestion(fresh(), 'sammlung', 'c2').blocked === true && M.deleteTour(fresh(), 'sammlung', 'c2').ok === false);
  says('P2', 'E7', hdr('sammeltouren', {}, 'csv'));
  says('P2', 'E9', hdr('sammeltour', { id: 'c1' }, 'csv'));
  const pdfN = M.exportFile(fresh(), 'sammeltour', { id: 'c1' }, 'pdf').pdf;
  for (const [k, v] of pdfN.lines) says('P2', 'E11', `${k}: ${v}`);
  says('P2', 'E11', pdfN.heading); says('P2', 'E11', pdfN.sums[0]);
  s = fresh('saisonstart');
  says('P2', 'E12', hdr('sammeltour', { id: 'c2' }, 'csv'));
  check('AC4-B P2-E12', 'Leere Tour: Datei nur mit Kopfzeile', M.exportFile(s, 'sammeltour', { id: 'c2' }, 'csv').csv === hdr('sammeltour', { id: 'c2' }, 'csv'));
  says('P2', 'E12', 'Keine Zeilen. Die Datei enthält nur die Spaltenköpfe.');

  s = fresh(); M.saveRegistration(s, valid, null);
  says('P3', 'E2', M.saveStreet(s, { ...M.streetInput(M.byId(s.streets, 's1')), collectionTourId: 'c2' }, 's1').message);
  says('P3', 'E7', hdr('strassen', {}, 'csv'));
  const p3e7 = M.exportFile(fresh(), 'strassen', { q: 'Süd' }, 'csv').rows.map(r => r[4]).join(' und ');
  says('P3', 'E7', p3e7);
  const p3e8 = M.exportFile(fresh(), 'strassen', { sort: 'tour' }, 'xlsx').rows;
  says('P3', 'E8', p3e8.map(r => r[4]).join(', ')); says('P3', 'E8', p3e8.map(r => r[11]).join(', '));
  says('P3', 'E9', hdr('annahmestellen', {}, 'csv'));
  s = fresh(); M.savePoint(s, { name: 'Annahme Bahnhof', address: 'Bahnhofstraße 2, 99999 Musterstadt' }, null);
  says('P3', 'E11', M.deleteQuestion(s, 'point', 'p1').text); says('P3', 'E11', M.deleteQuestion(s, 'point', 'p1').confirm, 'when');
  says('P3', 'E11', M.deletePoint(s, 'p1').message);
  check('AC4-B P3-E11', 'Annahmestelle löschen nimmt ihre Abholungen mit, die andere Stelle bleibt', s.registrations.length === 0 && s.points.map(p => p.name).join() === 'Annahme Bahnhof');
  s = fresh();
  says('P3', 'E12', M.deleteQuestion(s, 'street', 's4').text); says('P3', 'E12', M.deleteQuestion(s, 'street', 's4').confirm, 'when');
  says('P3', 'E12', M.deleteStreet(s, 's4').message);
  check('AC4-B P3-E12', 'Straße löschen: Tour Süd zeigt nur noch Birkenallee 21', JSON.stringify(addrs(s, 'c2')) === '["Birkenallee 21"]');

  s = fresh();
  says('P4', 'E1', M.saveTour(s, 'zettel', { name: 'Zettel Süd', staff: 'Jugendgruppe C' }, null).message);
  says('P4', 'E1', M.distributionTourSummaries(s).map(t => t.tour.name).join(', '));
  says('P4', 'E5', M.deleteQuestion(fresh(), 'zettel', 'd2').text);
  says('P4', 'E6', hdr('zetteltouren', {}, 'csv'));
  const zp = M.exportFile(fresh(), 'zetteltour', { id: 'd1' }, 'pdf').pdf;
  says('P4', 'E8', zp.heading); says('P4', 'E8', 'Team: ' + zp.lines[0][1]); says('P4', 'E8', zp.sums[0]);
  says('P4', 'E8', zp.rows.map(r => `„${r.slice(0, 3).join(', ')}“`).join(', '));
  const zx = M.exportFile(fresh(), 'zetteltour', { id: 'd1' }, 'xlsx');
  check('AC4-B P4-E10', 'Excel im Zetteltourdetail: 16 Spalten, drei Straßen', zx.ok && zx.columns.length === 16 && zx.rows.map(r => r[4]).join() === 'Ahornweg,Birkenallee,Eichenstraße');
  s = fresh(); const zs = M.saveTour(s, 'zettel', { name: 'Zettel Süd', staff: 'Jugendgruppe C' }, null).tour;
  const zEmpty = M.exportFile(s, 'zetteltour', { id: zs.id }, 'pdf').pdf;
  check('AC4-B P4-E11', 'Leere Zetteltour: Ausdruck ohne Zeilen, Summe 0', zEmpty.rows.length === 0 && zEmpty.sums.join() === 'Summe Zettel: 0,Summe Zettel: 0');

  s = fresh(); s.currentUser = null;
  says('P5', 'E3', M.registerAccount(s, { email: 'neu@beispiel.de', password: 'x', confirm: 'x' }).message);
  const unconfirmed = M.login(s, { email: 'neu@beispiel.de', password: 'x' });
  says('P5', 'E4', unconfirmed.errors && unconfirmed.errors._form);
  check('AC4-B P5-E4', 'Unbestätigtes Konto: Anmeldung abgewiesen, niemand angemeldet', unconfirmed.ok === false && s.currentUser === null);
  says('P5', 'E5', M.requestPasswordReset(s, { email: 'orga@beispiel.de' }).message);
  says('P6', 'E1', M.saveUser(s, { email: 'team-west@beispiel.de', roles: ['Orga'], password: 'x', confirm: 'x' }, null).message);
  says('P6', 'E2', M.saveUser(s, { email: 'annahme@beispiel.de', roles: ['Orga'] }, 'u2').message);
  s = fresh();
  says('P6', 'E4', M.saveRole(s, { name: 'Fahrer' }).message);
  const dupRole = M.saveRole(s, { name: 'Fahrer' });
  says('P6', 'E5', dupRole.errors && dupRole.errors.roleName);
  check('AC4-B P6-E5', 'Doppelte Rolle abgewiesen, „Fahrer“ genau einmal', dupRole.ok === false && s.roles.filter(r => r.name === 'Fahrer').length === 1);
  says('P6', 'E6', M.deleteQuestion(fresh(), 'role', 'r2').text);

  // Straßenname im Export wie StreetEntity.DisplayName heute
  const dn = (low, high) => M.exportFile((() => { const x = fresh(); Object.assign(M.byId(x.streets, 's5'), { low, high }); return x; })(), 'strassen', { q: 'Linden' }, 'csv').rows[0][5];
  check('AC4-B Straßenname', 'Hausnummernbereich wie heute: alle, 1-50, 3-ꝏ, 3-',
    dn(1, 0) === 'Lindenstraße | Musterstadt' && dn(1, 50) === 'Lindenstraße 1-50 | Musterstadt' && dn(3, 0) === 'Lindenstraße 3-ꝏ | Musterstadt' && dn(3, 50) === 'Lindenstraße 3- | Musterstadt',
    [dn(1, 0), dn(1, 50), dn(3, 0), dn(3, 50)].join(' / '));
  const ahorn = 'Ahornweg 3-ꝏ | Musterstadt';
  const p1Lea = M.exportFile(fresh(), 'abholungen', { tourId: 'c1', sort: 'name' }, 'csv').rows[1];
  check('AC4-B P1-E11', 'Abholungsexport: Ahornweg ab 3 ohne Obergrenze', p1Lea[4] === 'Lea Probe' && p1Lea[6] === ahorn, p1Lea[6]);
  says('P1', 'E11', `Street „${ahorn}“`);
  const p3Ahorn = M.exportFile(fresh(), 'strassen', { sort: 'tour' }, 'xlsx').rows.find(r => r[4] === 'Ahornweg');
  check('AC4-B P3-E8', 'Straßenexport: Ahornweg ab 3 ohne Obergrenze', p3Ahorn[5] === ahorn, p3Ahorn[5]);
  says('P3', 'E8', `Ahornweg „${ahorn}“`);
  const p4Ahorn = M.exportFile(fresh(), 'zetteltour', { id: 'd1' }, 'csv').rows.find(r => r[4] === 'Ahornweg');
  check('AC4-B P4-E9', 'Zetteltourdetail: Ahornweg ab 3 ohne Obergrenze', p4Ahorn[5] === ahorn, p4Ahorn[5]);
  says('P4', 'E9', `Ahornweg „${ahorn}“`);

  // Beide Startlinks „Straßen zuordnen“ öffnen die passend gefilterte Straßenliste
  const startHtml = V.page({ state: fresh(), route: M.resolveRoute('#/start'), ui: {} });
  const todoLinks = [...startHtml.matchAll(/href="(#\/stammdaten\/strassen\?filter=[^"]+)">Straßen zuordnen</g)].map(m => m[1]);
  const rowsOf = h => [...V.page({ state: fresh(), route: M.resolveRoute(h), ui: {} }).matchAll(/<span class="row-title">([^<]+)</g)].map(m => m[1]);
  check('AC4-B P3-E3', 'Start: zwei Links „Straßen zuordnen“, je mit eigenem Filter, beide zeigen nur Lindenstraße',
    todoLinks.join() === '#/stammdaten/strassen?filter=ohne-sammlung,#/stammdaten/strassen?filter=ohne-zettel' && todoLinks.every(h => rowsOf(h).join() === 'Lindenstraße'),
    todoLinks.join() + ' :: ' + todoLinks.map(h => rowsOf(h).join()).join(' / '));
  says('P3', 'E3', 'Filter „Ohne Zetteltour“'); says('P1', 'E10', '„1 Straße ohne Zetteltour“'); says('P1', 'E10', '„/streets“');
  const blockedDlg = V.deleteDialog(fresh(), 'sammlung', 'c2');
  check('AC4-B P2-E6', 'Dialog für Tour mit Straßen: nur „Schließen“, kein Löschknopf', blockedDlg.includes('>Schließen</button>') && !blockedDlg.includes('btn danger'));
  const streetDlg = V.deleteDialog(fresh(), 'street', 's4');
  check('AC4-B P3-E12', 'Dialog für Straße mit Abholung: Knopf nennt die Folge', streetDlg.includes('>Straße und 1 Abholung löschen</button>') && streetDlg.includes('Mia Platzhalter, Kastanienweg 5a'));
  const pdfDlg = V.exportDialog({ state: fresh() }, 'sammeltour', { id: 'c1' }, 'pdf');
  check('AC4-B P2-E11', 'Vorschau des Ausdrucks zeigt Kopf, Team und Summe, ohne Telefon', pdfDlg.includes('Sammeltour: Tour Nord') && pdfDlg.includes('Summe Bäume: 2') && !pdfDlg.includes('0151 0000 0003'));
}

// ---------- AC4: Dateien, Eigenständigkeit, Pakete, Spezifikation ----------
{
  check('AC4-F1', 'Entwurf ist eigenständig: keine externen Adressen, Dateien oder Netzaufrufe',
    !/https?:\/\//i.test(html) && !/<link\b/i.test(html) && !/\bsrc=/i.test(html) && !/@import/i.test(html) && !/url\(/i.test(html) &&
    !/\bfetch\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon|localStorage|sessionStorage|document\.cookie/.test(html));
  check('AC4-F2', 'Entwurf nennt Entwurfsautor und Modell', /Claude, Modell Claude Opus 5\.5/.test(html));

  const idsOk = packages.length >= 1 && packages.length <= 20 && packages.every((p, i) => p.id === `P${i + 1}`);
  check('AC4-P1', 'Pakete: 1 bis 20, IDs P1, P2, … ohne Lücke', idsOk, pkgIds.join());
  const shapeOk = packages.every(p => typeof p.title === 'string' && p.title && typeof p.description === 'string' && p.description &&
    typeof p.criteria === 'string' && p.criteria && ['S', 'M', 'L'].includes(p.tier) && Array.isArray(p.dependsOn) && Array.isArray(p.examples));
  check('AC4-P2', 'Pakete haben Titel, Beschreibung, Kriterien, Stufe, Abhängigkeiten, Beispiele', shapeOk);
  check('AC4-P3', 'Abhängigkeiten zeigen nur auf frühere Pakete',
    packages.every((p, i) => p.dependsOn.every(d => pkgIds.indexOf(d) >= 0 && pkgIds.indexOf(d) < i)));
  check('AC4-P4', 'Beispiele: 1 bis 12 je Paket, IDs E1, E2, …, mit Ausgang, Aktion und Ergebnis',
    packages.every(p => p.examples.length >= 1 && p.examples.length <= 12 && p.examples.every((e, i) => e.id === `E${i + 1}` && e.given && e.when && e.then)));
  check('AC4-P5', 'Jedes Paket deckt mindestens einen Bereich ab', packages.every(p => M.AREAS.some(a => a.pkg === p.id)));
  const lTier = packages.filter(p => p.tier === 'L');
  check('AC4-P6', 'Jedes L-Paket hat eine Begründung in der Spezifikation', lTier.every(p => new RegExp(`${p.id}[^\\n]*Stufe L`).test(spec)));

  const words = t => (t.match(/[^\s|`#*>\-]+/g) || []).length;
  const shortPart = (spec.split('## Kurz gesagt')[1] || '').split(/\n## /)[0];
  check('AC4-S1', 'Spezifikation beginnt mit „Kurz gesagt“ (höchstens 300 Wörter)',
    /^# [^\n]+\n+## Kurz gesagt\n/.test(spec) && words(shortPart) <= 300, `${words(shortPart)} Wörter`);
  check('AC4-S2', '„Kurz gesagt“ ohne Tabellen, Codes, Pfade und Backticks', !/[`|]|\.md|\.html|\.json|\bAC\d|\bP\d\b/.test(shortPart));
  check('AC4-S3', 'Spezifikation höchstens 3000 Wörter', words(spec) <= 3000, `${words(spec)} Wörter`);
  const sections = ['## Ziel und Nutzer', '## Umfang', '## Ablauf', '## Abnahmekriterien', '## Entscheidungen', '## Arbeitspakete'];
  check('AC4-S4', 'Spezifikation hat alle Pflichtabschnitte', sections.every(x => spec.includes(x)), sections.filter(x => !spec.includes(x)).join());
  const blocks = [...spec.matchAll(/```(\w*)\n([\s\S]*?)```/g)];
  check('AC4-S5', 'Höchstens drei Skizzen, nur als Text, je höchstens 30 Zeilen zu 72 Zeichen',
    blocks.length <= 3 && blocks.every(b => b[1] === 'text' && b[2].split('\n').length <= 31 && b[2].split('\n').every(l => [...l].length <= 72)));
}

console.log(failed ? `\n${failed} Prüfung(en) fehlgeschlagen.` : '\nAlle Prüfungen bestanden.');
process.exit(failed ? 1 : 0);
