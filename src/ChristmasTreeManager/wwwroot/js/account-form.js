// Anmeldung ohne Seitenwechsel: sendet die Angaben des Anmeldeformulars per POST an die eigene App und meldet
// nur, mit welchem Status und an welcher Adresse die Antwort endete. Was das bedeutet, entscheidet die
// Anmeldeseite (Login.razor). Die Funktion speichert nichts im Browser und schreibt nichts ins Protokoll.
window.ctmAccount = {
    signIn: async function (fields) {
        var response = await fetch(new URL('Account/Login', document.baseURI), {
            method: 'POST',
            mode: 'same-origin',
            credentials: 'same-origin',
            cache: 'no-store',
            body: new URLSearchParams(fields)
        });
        return { status: response.status, url: response.url };
    }
};
