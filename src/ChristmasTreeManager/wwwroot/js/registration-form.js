// Kleiner Fokushelfer für den Arbeitsrahmen und das Erfassungsformular.
window.ctmForm = {
    focus: function (id) {
        var element = document.getElementById(id);
        if (element) {
            element.focus();
        }
    }
};
