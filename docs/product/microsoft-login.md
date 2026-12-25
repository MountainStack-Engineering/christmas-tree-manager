# Microsoft 365 für den Christmas Tree Manager

## Gast einladen

Mit Microsoft 365 und einem CTM-Konto mit Verwaltungsrecht anmelden. Am Computer unter **Verwaltung → Benutzer**, am Smartphone unter **Mehr → Benutzer** den Abschnitt **Microsoft-Gast einladen** öffnen. Dort die persönliche Feuerwehr-Adresse eingeben und bestätigen. Microsoft kann die Verwaltungsperson erneut zur Anmeldung oder zur Zustimmung auffordern. Dasselbe Konto verwenden.

Microsoft versendet eine Einladung zur Gastmitgliedschaft im MountainStack-Mandanten. CTM speichert den verknüpften Gast zunächst ohne Passwort, Rollen und Touren. Die Startseite bestätigt die Anmeldung, auch wenn noch keine Fachrechte vergeben wurden. Die Orga weist die benötigten Rollen und Touren unter **Bearbeiten** zu. „Microsoft 365 verknüpft“ bestätigt die lokale Zuordnung. Die Annahme der Einladung ist in Entra sichtbar.

Die Einladungsfunktion akzeptiert nur neue Adressen unter `feuerwehr-traunstein.de`. Bestehende Konten werden niemals allein aufgrund einer übereinstimmenden Adresse zusammengeführt. Bei einer unklaren Versandmeldung zuerst in Entra nachsehen. Die Graph-Einladung und das lokale Speichern bilden keine gemeinsame Transaktion. Löschen eines CTM-Kontos löscht den Gast im Verzeichnis nicht.

## Einrichtung

- Eine mandantenspezifische Web-App mit `https://ctm.mountainstack.dev/signin-oidc` und `https://ctm.mountainstack.dev/signout-callback-oidc` registrieren. Die App verwendet den Authorization Code Flow mit PKCE und den Scopes `openid` und `profile`. Die Anmeldung ruft Graph nicht auf.
- Für Einladungen die **delegierte** Microsoft-Graph-Berechtigung [User.Invite.All](https://learn.microsoft.com/en-us/graph/api/invitation-post) genehmigen. Die Verwaltungsperson muss auch im Mandanten Gäste einladen dürfen. CTM fordert den Scope ausschließlich für diese Aktion an. Der Zugriffstoken bleibt nur für den Aufruf im aktuellen HTTP-Request.
- Die Zugangsliste liegt in der CTM-Identity-Datenbank. Entra-Mitgliedschaft allein gewährt keinen CTM-Zugang. Bestehende Konten nach individueller Prüfung über `AspNetUserLogins` mit `LoginProvider=CTM-Entra`, `ProviderKey=<Mandanten-GUID>:<Objekt-GUID>` (Kleinbuchstaben, mit Bindestrichen), `ProviderDisplayName=Microsoft 365` und der lokalen `UserId` zuordnen. Keine doppelte Zuordnung zulassen. Das eingebaute Konto ist gesperrt. Vor Änderungen sichern.
- In der geschützten Serverdatei `/etc/ctm/app.env` die Werte `Entra__TenantId`, `Entra__ClientId`, `Entra__ClientSecret` und `Entra__Mode=Pilot` setzen. Das Secret vor Ablauf ersetzen und die App neu starten. Compose verbindet die App über einen TCP-Proxy mit den beiden festen Microsoft-Zielen. TLS und Zertifikatsprüfung bleiben in der App.
- Im Pilot bleibt Cloudflare Access eingeschaltet. Microsoft-Anmeldung, Abmeldung, erneute Anmeldung, Rechte und Einladungsformular prüfen. Danach `Entra__Mode=Only` setzen und neu starten. Mit einer neuen Sitzung kontrollieren, dass die lokale Anmeldung abgewiesen wird, ein unzugeordnetes Microsoft-Konto keinen Zugang erhält und das verknüpfte Verwaltungskonto funktioniert.
- Erst nach diesem Nachweis im Terraform-Root `infra/terraform/edge` den Wert `microsoft_login_verified=true` dauerhaft im geschützten Betriebseingang setzen. Der Standardwert bleibt `false`. Der Plan darf nur die CTM-Access-Anwendung und ihre Richtlinie entfernen sowie die zugehörige Tokenprüfung im Tunnel abschalten. DNS und Tunnel bleiben. Der QR-Einstieg nutzt weiterhin Tourcode und PIN. Der öffentliche Einstieg muss nachher ohne Cloudflare-Abfrage die Anmeldung liefern und anonyme Exporte mit HTTP 401 ablehnen.
- Rückweg in umgekehrter Reihenfolge. Zuerst Cloudflare Access und Tunnelprüfung wiederherstellen und prüfen. Erst dahinter wieder `Pilot` oder `Off` verwenden. Bei einer Störung `ctm close` verwenden.

Die Microsoft-Sitzung läuft nach acht Stunden ab. Bei dringendem Entzug die Verknüpfung in CTM entfernen oder das Konto dort sperren. Der Zugriff wird beim nächsten geschützten Aufruf erneut geprüft. Eine Sperre nur in Entra erreicht laufende Sitzungen nicht sofort.

## Tests

`dotnet run --file tests/ctm-microsoft/RunMicrosoft.cs` prüft den OIDC-Ablauf mit Testanbieter, echtem Identity-Cookie und isoliertem Graph-Ersatz. Der Test sendet keine E-Mails.
