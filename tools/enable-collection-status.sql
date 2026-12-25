-- Optional für bereits aktivierte Rollenrechte (SQLite und PostgreSQL).
-- Zuerst Konto- und Rollenzuordnung prüfen. Nur die ID einer freigegebenen
-- Orga-Rolle mit Verwaltung, Tourpflege und Leserecht für alle Touren eintragen.
-- Ohne eingesetzte ID und bei erneutem Aufruf bleibt die Datenbank unverändert.
INSERT INTO "AspNetRoleClaims" ("RoleId", "ClaimType", "ClaimValue")
SELECT r."Id", 'ctm:recht', 'sammlung.einsatz:alle'
FROM "AspNetRoles" r
JOIN "AspNetRoleClaims" c ON c."RoleId" = r."Id" AND c."ClaimType" = 'ctm:recht'
WHERE r."Id" = '<GEPRUEFTE-ROLLEN-ID>'
GROUP BY r."Id"
HAVING COUNT(DISTINCT CASE WHEN c."ClaimValue" IN
    ('verwaltung.konten', 'sammlung.pflegen', 'sammlung.lesen:alle') THEN c."ClaimValue" END) = 3
   AND SUM(CASE WHEN c."ClaimValue" LIKE 'sammlung.einsatz%' THEN 1 ELSE 0 END) = 0;
