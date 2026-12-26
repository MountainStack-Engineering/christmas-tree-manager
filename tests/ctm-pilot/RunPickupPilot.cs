#:property TargetFramework=net10.0
#:property PublishAot=false
#:project ../ctm-pilot-build/CtmPilot.csproj

// CTM: Abholpilot, Arbeitsoberfläche, Sammlung und Annahmestellen (Issues #9, #16, #17 und #18),
// Benutzer und Rollen (Issue #21, Paket P6 der Spezifikation 14), Anmeldung und Profil (Issue #20, Paket P5),
// die Seite zum Bearbeiten einer Straße über ihre ID (Issue #41, Teil von P3) und die Zettelverteilung (Issue #19, Paket P4).
//
// Browserloser Durchlauftest gegen das App-Projekt. Er rendert die echten Blazor-Komponenten im
// gemeinsamen Rahmen (MainLayout mit der Seite „Abholung erfassen“, der Abholungsliste und „Mehr“,
// dazu RegistrationsForCollectionTour, die Seiten der Annahmestellen: Liste, „Neue Annahmestelle“
// und Bearbeiten, und die Seiten der Zettelverteilung: Tourliste, „Neue Zetteltour“, Bearbeiten und
// Tourdetail samt Exportdialog) serverseitig, löst die Formularereignisse wie der Browser aus
// und nutzt die echte EF-Core-Speicherung in frischen, temporären SQLite-Datenbanken mit
// synthetischen Daten. Nur die Browserdienste (JavaScript-Interop, Navigation) sind ersetzt.
//
// Für Benutzer und Rollen läuft zusätzlich die echte App im selben Prozess an der Loopback-Adresse: Die Seiten
// sprechen über den SecurityService mit ihren Identity-Endpunkten, angemeldet wird über den Anmeldeweg der App.
// Die Zugriffstests rufen die Verwaltungsseiten dort außerdem über den Router der App auf, als Gast und angemeldet.
//
// Rollenrechte (Issue #36, Paket P1 der Spezifikation 32): Rechteseite, Entscheider, Verwaltungsregeln, Übergang
// mit Startbelegung und die Durchsetzung in Fachdienst, Fachseiten, Exporten und Technikadressen, gegen die echte
// App im selben Prozess und gegen gerenderte Seiten.
//
// Die P5-Suite rendert die App über ihren Router (Routes.razor) und spricht für Anmeldung, Registrierung,
// Passwortanfrage und Passwortänderung über HTTP mit einem Testhost an der Loopback-Adresse. Der Testhost
// baut den Kontoteil von Program.cs nach: AccountController, Identity und Cookie-Sitzungen der App auf
// SQLite, mit einem eigenen Test-Postfach.
//
// Die P4-Suite (Issue #19) bedient Tourliste, Formular, Tourdetail und Exportdialog der Zettelverteilung und lädt
// jede Datei über die Adresse des Dialogs durch den echten ExportController: CSV und Excel werden gelesen, im PDF
// der Text samt seiner Position auf der Seite.
//
// Kennzeichen: Die Beispiele des Pakets P1 heißen P1-E1 bis P1-E7, die des Pakets P2 P2-E1 bis P2-E12, das des
// Pakets P3 P3-E6, die des Pakets P6 (Issue #21) P6-E1 bis P6-E6, die des Pakets P5 (Issue #20) P5-E1 bis P5-E9
// neben P5-K1 bis P5-K5, die Kriterien des Pilots aus Issue #9 Pilot-AC1 bis Pilot-AC3. Die bloßen IDs E1 bis E12 und
// AC1 bis AC6 gehören Issue #36, I50-AC1 und I50-AC2 dem Startprotokoll ohne Verbindungsdaten (Issue #50).
//
// Aufruf aus dem Repository-Wurzelverzeichnis:
//   dotnet run --file tests/ctm-pilot/RunPickupPilot.cs
// Exitcode 0 = alle Prüfungen grün und jede Kriteriums-ID der sechs Suiten geprüft, 1 = mindestens eine Abweichung.
//
// Derselbe Lauf gehört zum Release-Build der Projektmappe (tests/ctm-pilot-build/CtmPilot.csproj) und
// damit zur Prüfung „verify“ der CI: Eine Abweichung lässt den Build scheitern.

return await PilotRunner.Execute();
