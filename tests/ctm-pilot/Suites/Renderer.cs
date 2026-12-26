/// <summary>Eine Bediensitzung: der gemeinsame Rahmen (MainLayout mit Dialog-Host) und darin eine Seite.</summary>
sealed class UiSession : IAsyncDisposable
{
    private readonly AsyncServiceScope _scope;
    private readonly PilotRenderer _renderer;
    private int _rootId;
    private int _generation;

    public List<object?> ClosedResults { get; } = [];
    public List<string> OpenedDialogs { get; } = [];
    /// <summary>Optionen des zuletzt geöffneten Dialogs, zum Beispiel ob er mit Esc schließt.</summary>
    public DialogOptions? LastDialogOptions { get; private set; }
    public PilotNavigationManager Nav { get; }
    public PilotJsRuntime Js { get; }
    public IReadOnlyList<Exception> Errors => _renderer.Errors;
    public string ErrorText => string.Join(" | ", Errors.Select(e => e.Message));

    private UiSession(AsyncServiceScope scope)
    {
        _scope = scope;
        _renderer = new PilotRenderer(scope.ServiceProvider);
        Nav = scope.ServiceProvider.GetRequiredService<PilotNavigationManager>();
        Js = scope.ServiceProvider.GetRequiredService<PilotJsRuntime>();
        var dialogs = scope.ServiceProvider.GetRequiredService<DialogService>();
        dialogs.OnOpen += (title, _, _, options) =>
        {
            OpenedDialogs.Add(title ?? string.Empty);
            LastDialogOptions = options;
        };
        dialogs.OnClose += result => ClosedResults.Add(result);
    }

    public static async Task<UiSession> Start<TPage>(IServiceProvider services, string address, bool signedIn = false, Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        var session = new UiSession(services.CreateAsyncScope());
        session.Nav.Place(address);
        session.Nav.Navigations.Clear();
        if (signedIn)
        {
            // Angemeldeter Principal ohne NameIdentifier: Der Dienst ruft dann kein Benutzerkonto über HTTP ab.
            var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, Store.Backend?.UiUser ?? "orga@beispiel.de")], "Pilot"));
            await session._scope.ServiceProvider.GetRequiredService<SecurityService>().InitializeAsync(new AuthenticationState(principal));
        }
        session._rootId = await session._renderer.RenderRoot<MainLayout>(session.BodyOf(typeof(TPage), parameters));
        return session;
    }

    /// <summary>
    /// Ein Seitenaufruf der P5-Suite: rendert die App über ihren Router (Routes.razor) samt Anmeldeprüfung und Layout
    /// der Seite. <paramref name="prepare"/> richtet die Dienste der neuen Sitzung ein, bevor etwas rendert.
    /// </summary>
    public static async Task<UiSession> Open(IServiceProvider services, string address, Action<IServiceProvider> prepare)
    {
        var session = new UiSession(services.CreateAsyncScope());
        prepare(session._scope.ServiceProvider);
        session.Nav.Place(address);
        session.Nav.Navigations.Clear();
        session._rootId = await session._renderer.RenderRoot<Routes>([]);
        return session;
    }

    /// <summary>Zeigt nach einer Navigation die Zielseite in derselben Sitzung, wie es sonst der Router tut.</summary>
    public async Task Show<TPage>(Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        await _renderer.SetParameters(_rootId, BodyOf(typeof(TPage), parameters));
    }

    /// <summary>Die Seite als Inhalt des Rahmens; Routenparameter wie die Id eines Kontos übergibt sonst der Router.</summary>
    private Dictionary<string, object?> BodyOf(Type page, Dictionary<string, object?>? parameters)
    {
        var key = ++_generation;
        var path = Nav.ToBaseRelativePath(Nav.Uri).Split('?', '#')[0].Trim('/');
        var segments = path.Split('/');
        var route = page.GetCustomAttributes<RouteAttribute>().Select(attribute => attribute.Template.Trim('/').Split('/'))
            .FirstOrDefault(parts => parts.Length == segments.Length
                && parts.Zip(segments).All(pair => pair.First.StartsWith('{') || pair.First.Equals(pair.Second, StringComparison.OrdinalIgnoreCase)));
        return new()
        {
            ["Body"] = (RenderFragment)(builder =>
            {
                builder.OpenComponent(0, page);
                builder.SetKey(key);
                // Routenparameter aus der Adresse, wie sie der Router übergibt; ausdrücklich genannte Parameter gehen vor.
                var values = new Dictionary<string, object?>();
                if (route is not null)
                {
                    foreach (var (part, segment) in route.Zip(segments))
                        if (part.StartsWith('{')) values[part.Trim('{', '}')] = Uri.UnescapeDataString(segment);
                }
                foreach (var (name, value) in parameters ?? []) values[name] = value;
                foreach (var (name, value) in values) builder.AddAttribute(1, name, value);
                builder.CloseComponent();
            })
        };
    }

    /// <summary>Folgt einem Link der Seite wie der Router: navigiert zu seinem Ziel und zeigt die Zielseite.</summary>
    public async Task Follow<TPage>(Node link) where TPage : IComponent
    {
        Nav.NavigateTo(link.Attr("href") ?? throw new InvalidOperationException("Linkziel fehlt."));
        await Show<TPage>();
    }

    /// <summary>Folgt einem Link der Benutzer- und Rollenverwaltung: setzt die Adresse und zeigt die Zielseite, sobald sie über die Endpunkte der App gelesen hat.</summary>
    public async Task FollowLoaded<TPage>(Node link, Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        Nav.Place(PathOf(link)!.TrimStart('/'));
        Nav.Navigations.Clear();
        await ShowLoaded<TPage>(parameters);
    }

    public async Task ShowLoaded<TPage>(Dictionary<string, object?>? parameters = null) where TPage : IComponent
    {
        await Show<TPage>(parameters);
        await Loaded();
    }

    /// <summary>Wartet, bis die Seite über die Endpunkte der App gelesen hat: Tabelle, Formular, Leerzustand oder Ladefehler stehen da.</summary>
    public async Task<UiSession> Loaded()
    {
        await WaitFor(() => Tree().All(n => n.HasClass("ctm-page")).Any(page => page.All(n => n.Name is "table" or "form" || n.HasClass("ctm-empty") || n.Attr("id") == "load-error").Any()), "Die Seite hat ihre Daten gelesen");
        return this;
    }

    // ---- Rollen-Checkboxen des Benutzerformulars ----

    public Node RoleBox(string roleName) => Tree().All(n => n.Name == "label" && n.Text().Trim() == roleName).SelectMany(label => label.All(n => n.Name == "input" && n.Attr("type") == "checkbox")).Single();

    public Task Tick(string roleName, bool on) => _renderer.Dispatch(RoleBox(roleName), "onchange", new ChangeEventArgs { Value = on });

    public List<string> RoleChoices() => Tree().All(n => n.Name == "label" && n.All(c => c.Name == "input" && c.Attr("type") == "checkbox").Any()).Select(label => label.Text().Trim()).ToList();

    public List<string> Ticked() => Tree().All(n => n.Name == "label" && n.All(c => c.Name == "input" && c.Attr("type") == "checkbox" && c.Attributes.ContainsKey("checked")).Any()).Select(label => label.Text().Trim()).ToList();

    /// <summary>Art der Meldung in der Statusausgabe: „ok“, „warn“ oder „error“.</summary>
    public string? StatusKindShown() => Tree().ById("status")?.All(n => n.HasClass("ctm-flash")).Select(n => n.HasClass("error") ? "error" : n.HasClass("warn") ? "warn" : "ok").SingleOrDefault();

    // ---- Löschrückfrage der Benutzer- und Rollenverwaltung ----

    public Node? Question() => Tree().All(n => n.Component is ConfirmDelete).SingleOrDefault();

    /// <summary>Klickt „Löschen“ und wartet, bis die Rückfrage offen ist. Die Seite liest davor frisch.</summary>
    public async Task AskDelete(Node deleteButton)
    {
        var opened = OpenedDialogs.Count;
        await ClickWithoutWaiting(deleteButton);
        await WaitFor(() => OpenedDialogs.Count > opened && Question() is not null, "Löschrückfrage öffnet sich");
    }

    /// <summary>Beantwortet die offene Rückfrage über eine ihrer Schaltflächen und wartet auf das Ende der Aktion.</summary>
    public async Task Answer(string buttonId, Func<bool> finished)
    {
        await ClickWithoutWaiting(Question()!.ById(buttonId)!);
        await WaitFor(() => Question() is null && finished(), "Rückfrage schließt und die Aktion endet");
    }

    /// <summary>Schließt die offene Rückfrage ohne Ergebnis, wie es der Dialog des Rahmens bei Esc tut.</summary>
    public async Task CloseQuestionLikeEsc(Func<bool> finished)
    {
        var dialogs = _scope.ServiceProvider.GetRequiredService<DialogService>();
        await _renderer.Dispatcher.InvokeAsync(() => dialogs.Close(null));
        await _renderer.Settle();
        await WaitFor(() => Question() is null && finished(), "Rückfrage schließt mit Esc");
    }

    public Node Tree() => _renderer.Tree(_rootId).GetAwaiter().GetResult();
    public Node PageNode<T>() => Tree().All(n => n.Component is T).Single();
    public bool PageShown<T>() => Tree().All(n => n.Component is T).Any();
    public Task WaitFor(Func<bool> condition, string what) => _renderer.WaitFor(condition, what);
    public Task Dispatch(Node node, string eventName, EventArgs args) => _renderer.Dispatch(node, eventName, args);

    /// <summary>Führt eine Aktion an einer Komponente auf dem Dispatcher aus, etwa einen Spaltenfilter der Radzen-Tabelle, und wartet, bis alles gerendert ist.</summary>
    public async Task Run(Func<Task> action)
    {
        await _renderer.Dispatcher.InvokeAsync(action);
        await _renderer.Settle();
    }

    public Task Click(Node node) => _renderer.Dispatch(node, "onclick", new MouseEventArgs());

    /// <summary>Für Klicks, deren Handler auf einen Dialog wartet und erst nach dessen Schließen zurückkehrt.</summary>
    public async Task ClickWithoutWaiting(Node node)
    {
        _ = _renderer.Dispatch(node, "onclick", new MouseEventArgs());
        await _renderer.Settle();
    }

    public string? PathOf(Node? link) => link?.Attr("href") is { } href ? Nav.ToAbsoluteUri(href).PathAndQuery : null;

    // ---- Felder der neuen Seiten (native Eingabefelder) ----

    public Node Field(string name) => Tree().All(n => n.Name is "input" or "select" or "textarea" && n.Attr("name") == name).Single();
    public string Value(string name) => Field(name).Attr("value") ?? string.Empty;

    public async Task Type(string name, string value)
    {
        var field = Field(name);
        // Die Felder binden bei jeder Eingabe, damit Strg+Enter auch den Wert des aktiven Felds sieht.
        await _renderer.Dispatch(field, field.Events.ContainsKey("oninput") ? "oninput" : "onchange", new ChangeEventArgs { Value = value });
    }

    public async Task Choose(string name, string optionText)
    {
        var select = Field(name);
        var option = select.All(n => n.Name == "option" && n.Text().Trim().StartsWith(optionText, StringComparison.Ordinal)).First();
        await _renderer.Dispatch(select, "onchange", new ChangeEventArgs { Value = option.Attr("value") });
    }

    public string ChosenText(string name)
    {
        var select = Field(name);
        var value = select.Attr("value") ?? string.Empty;
        return select.All(n => n.Name == "option" && (n.Attr("value") ?? string.Empty) == value).Select(n => n.Text().Trim()).FirstOrDefault() ?? string.Empty;
    }

    public string? ErrorAt(string field) => Tree().ById($"f-{field}-err") is { } error && !error.Attributes.ContainsKey("hidden") ? error.Text().Trim() : null;

    public List<string> VisibleErrors() => Tree().All(n => n.HasClass("ctm-err") && !n.Attributes.ContainsKey("hidden")).Select(n => n.Text().Trim()).ToList();

    public string? LabelOf(string fieldId) => Tree().All(n => n.Name == "label" && n.Attr("for") == fieldId).Select(Markup.LabelText).SingleOrDefault();

    public List<string> StatusLines() => Tree().ById("status")?.All(n => n.Name == "p").Select(n => n.Text().Trim()).ToList() ?? [];

    public Node NativeButton(string text) => Tree().All(n => n.Name == "button" && n.Text().Trim() == text).Single();

    public async Task Submit(string formClass)
    {
        var form = Tree().All(n => n.Name == "form" && n.HasClass(formClass)).Single();
        await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    public List<string> Headings() => Tree().All(n => n.Name == "h1").Select(n => n.Text().Trim()).ToList();

    /// <summary>Die Fehlerliste, wenn sie sich als Alarm meldet: ihre Absätze und Einträge, mit Leerzeichen verbunden.</summary>
    public string? Alert() => Tree().ById("err-summary") is { } alert && alert.Attr("role") == "alert"
        ? string.Join(" ", alert.All(n => n.Name is "p" or "button").Select(n => Regex.Replace(n.Text(), @"\s+", " ").Trim()))
        : null;

    /// <summary>
    /// Klick auf die Submit-Schaltfläche des einzigen Formulars der Seite: Im Browser löst er das Absenden aus.
    /// Eine gesperrte oder anders beschriftete Schaltfläche ist ein Fehler des Tests.
    /// </summary>
    public async Task SubmitForm(string buttonText)
    {
        var form = Tree().All(n => n.Name == "form").Single();
        var button = form.All(n => n.Name == "button" && n.Attr("type") == "submit").Single();
        if (button.Text().Trim() != buttonText || button.Attributes.ContainsKey("disabled"))
            throw new InvalidOperationException($"Submit-Schaltfläche „{buttonText}“ fehlt oder ist gesperrt: „{button.Text().Trim()}“.");
        await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
    }

    /// <summary>Klick auf einen Link innerhalb der App: Die Sitzung bleibt, der Router zeigt die Zielseite.</summary>
    public async Task FollowLink(string text)
    {
        var link = Tree().All(n => n.Name == "a" && Regex.Replace(n.Text(), @"\s+", " ").Trim() == text).SingleOrDefault()
            ?? throw new InvalidOperationException($"Der Link „{text}“ fehlt auf {Nav.Uri}: [{string.Join(" | ", Tree().All(n => n.Name == "a").Select(a => $"{a.Text().Trim()} -> {a.Attr("href")}"))}] {ErrorText}");
        await _renderer.Dispatcher.InvokeAsync(() => Nav.Place(link.Attr("href")!));
        await _renderer.Settle();
    }

    public HotKeyEntry CtrlEnterEntry()
    {
        // Stabiler Einstieg der Seite statt eines privaten Felds: das Tastenkürzel, wie es das Browser-Skript aufruft.
        var page = (AddRegistration)PageNode<AddRegistration>().Component!;
        return page.Shortcuts!.HotKeyEntries.OfType<HotKeyEntryByCode>().Single(e => e.Code == Code.Enter && e.Modifiers == ModCode.Ctrl);
    }

    public async Task Save(Pilot.Trigger trigger)
    {
        switch (trigger)
        {
            case Pilot.Trigger.CtrlEnterHotKey:
                var entry = (HotKeyEntryByCode)CtrlEnterEntry();
                await _renderer.Dispatcher.InvokeAsync(entry.InvokeAction);
                await _renderer.Settle();
                break;
            case Pilot.Trigger.SaveAndNewButton:
                await Click(NativeButton("Speichern & neu"));
                break;
            default:
                // Im Browser löst der Klick auf die Submit-Schaltfläche „Speichern“ das Absenden des Formulars aus.
                var form = Tree().All(n => n.Name == "form" && n.HasClass("ctm-form")).Single();
                _ = form.All(n => n.Name == "button" && n.Attr("type") == "submit" && n.Text().Trim() == "Speichern").Single();
                await _renderer.Dispatch(form, "onsubmit", EventArgs.Empty);
                break;
        }
    }

    // ---- Dialoge der heutigen Seiten (Radzen) ----

    public bool DialogOpen<TDialog>() => Tree().All(n => n.Component is TDialog).Any();
    public Node DialogNode<TDialog>() => Tree().All(n => n.Component is TDialog).SingleOrDefault() ?? throw new InvalidOperationException($"Dialog {typeof(TDialog).Name} ist nicht geöffnet.");

    public async Task OpenRadzenDialog<TDialog>(string buttonText)
    {
        await ClickWithoutWaiting(Tree().All(n => n.IsButton(buttonText)).Single());
        await _renderer.WaitFor(DialogOpen<TDialog>, $"Dialog {typeof(TDialog).Name} öffnet sich");
    }

    public async Task<bool> EscapeRadzenDialog()
    {
        if (LastDialogOptions?.CloseDialogOnEsc != true) return false;
        var dialogs = _scope.ServiceProvider.GetRequiredService<DialogService>();
        return await _renderer.Dispatcher.InvokeAsync(() => dialogs.TryCloseFromJs(null));
    }

    public async Task ChangeInDialog<TDialog>(string fieldName, string value)
    {
        var input = DialogNode<TDialog>().All(n => n.Name == "input" && n.Attr("name") == fieldName).Single();
        await _renderer.Dispatch(input, "onchange", new ChangeEventArgs { Value = value });
    }

    public async Task SelectDropDownItem<TDialog>(string fieldName, string itemText)
    {
        var component = DialogNode<TDialog>().All(n => n.Component is not null && n.Component.GetType().GetProperty("Name")?.GetValue(n.Component) is string name && name == fieldName
            && n.Component.GetType().IsGenericType
            && (n.Component.GetType().GetGenericTypeDefinition() == typeof(RadzenDropDown<>)
                || n.Component.GetType().GetGenericTypeDefinition() == typeof(RadzenDropDownDataGrid<>))).Single().Component!;
        var data = ((System.Collections.IEnumerable)component.GetType().GetProperty("Data")!.GetValue(component)!).Cast<object>().ToList();
        var textProperty = (string)component.GetType().GetProperty("TextProperty")!.GetValue(component)!;
        var item = data.Single(d => d.GetType().GetProperty(textProperty)!.GetValue(d)?.ToString() == itemText);
        // Die Auswahl ist virtualisiert; gleiche Methode, die ein Klick auf den Listeneintrag im Browser auslöst.
        var select = component.GetType().GetMethod("SelectItem", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, [typeof(object), typeof(bool)])!;
        await _renderer.Dispatcher.InvokeAsync(() => (Task)select.Invoke(component, [item, true])!);
        await _renderer.Settle();
    }

    public async Task SubmitRadzenDialog<TDialog>(string buttonText)
    {
        var dialog = DialogNode<TDialog>();
        // Im Browser löst der Klick auf eine Submit-Schaltfläche erst click, dann submit aus.
        var button = dialog.All(n => n.IsButton(buttonText)).Single();
        if (button.Events.ContainsKey("onclick")) await _renderer.Dispatch(button, "onclick", new MouseEventArgs());
        _ = _renderer.Dispatch(dialog.All(n => n.Name == "form").Single(), "onsubmit", EventArgs.Empty);
        await _renderer.Settle();
        try { await _renderer.WaitFor(() => !DialogOpen<TDialog>(), $"Dialog {typeof(TDialog).Name} schließt nach dem Speichern"); }
        catch (TimeoutException) { /* die folgenden Prüfungen melden den offenen Dialog */ }
    }

    public async ValueTask DisposeAsync()
    {
        await _renderer.DisposeAsync();
        await _scope.DisposeAsync();
    }
}

/// <summary>Minimaler serverseitiger Renderer ohne Browser: hält die Render-Bäume und dispatcht Ereignisse.</summary>
/// <summary>
/// Hält auf Wunsch die nächste Datenbankabfrage der Oberfläche an, bis der Test sie freigibt. So sieht ein Test den
/// Zwischenrender einer Aktion, deren frische Prüfung noch wartet, wie bei einer langsamen Datenbank im Betrieb.
/// </summary>
sealed class QueryPause : Microsoft.EntityFrameworkCore.Diagnostics.DbCommandInterceptor
{
    public static readonly QueryPause Instance = new();
    private readonly object _lock = new();
    private TaskCompletionSource? _reached;
    private TaskCompletionSource? _release;
    private Func<string, bool>? _when;

    /// <summary>
    /// Hält die nächste Abfrage an, mit <paramref name="when"/> die nächste, deren Befehlstext passt. Liefert, wann sie
    /// erreicht ist, und die Freigabe.
    /// </summary>
    public (Task Reached, Action Release) Arm(Func<string, bool>? when = null, Exception? failure = null)
    {
        lock (_lock)
        {
            var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            (_reached, _release, _when) = (reached, release, when);
            return (reached.Task, () =>
            {
                if (failure is null) release.TrySetResult();
                else release.TrySetException(failure);
            });
        }
    }

    public void Disarm()
    {
        lock (_lock) (_reached, _release, _when) = (null, null, null);
    }

    private async Task PauseIfArmed(System.Data.Common.DbCommand command)
    {
        TaskCompletionSource? reached, release;
        lock (_lock)
        {
            if (_when is { } when && !when(command.CommandText)) return;
            (reached, release) = (_reached, _release);
            (_reached, _release, _when) = (null, null, null);
        }
        if (reached is not null && release is not null)
        {
            reached.TrySetResult();
            await release.Task;
        }
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader>> ReaderExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await PauseIfArmed(command);
        return result;
    }

    // Synchrone Befehle hält nur eine Pause mit Befehlsfilter an. Sie blockiert den Thread des Aufrufers, deshalb gilt sie
    // nicht für die ungefilterte Pause der Oberfläche, deren Abfragen auf dem Dispatcher laufen.
    private void PauseIfFiltered(System.Data.Common.DbCommand command)
    {
        bool filtered;
        lock (_lock) filtered = _when is not null;
        if (filtered) PauseIfArmed(command).GetAwaiter().GetResult();
    }

    public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> ReaderExecuting(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<System.Data.Common.DbDataReader> result)
    {
        PauseIfFiltered(command);
        return result;
    }

    public override Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> NonQueryExecuting(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result)
    {
        PauseIfFiltered(command);
        return result;
    }

    public override async ValueTask<Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int>> NonQueryExecutingAsync(
        System.Data.Common.DbCommand command, Microsoft.EntityFrameworkCore.Diagnostics.CommandEventData eventData,
        Microsoft.EntityFrameworkCore.Diagnostics.InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await PauseIfArmed(command);
        return result;
    }
}

sealed class PilotRenderer(IServiceProvider services) : Renderer(services, services.GetRequiredService<ILoggerFactory>())
{
    private readonly Dispatcher _dispatcher = Dispatcher.CreateDefault();
    public List<Exception> Errors { get; } = [];

    public override Dispatcher Dispatcher => _dispatcher;

    protected override void HandleException(Exception exception) => Errors.Add(exception);

    protected override Task UpdateDisplayAsync(in RenderBatch renderBatch) => Task.CompletedTask;

    // Der Test steht für die laufende Sitzung nach dem Vorrendern: Die Komponenten sind bedienbar.
    protected override RendererInfo RendererInfo { get; } = new("Pilot", isInteractive: true);

    public async Task<int> RenderRoot<T>(Dictionary<string, object?> parameters) where T : IComponent
    {
        var id = await Dispatcher.InvokeAsync(async () =>
        {
            var component = InstantiateComponent(typeof(T));
            var componentId = AssignRootComponentId(component);
            await RenderRootComponentAsync(componentId, ParameterView.FromDictionary(parameters));
            return componentId;
        });
        await Settle();
        return id;
    }

    /// <summary>Übergibt der Wurzelkomponente neue Parameter, zum Beispiel eine andere Seite als Inhalt des Rahmens.</summary>
    public async Task SetParameters(int componentId, Dictionary<string, object?> parameters)
    {
        await Dispatcher.InvokeAsync(() => RenderRootComponentAsync(componentId, ParameterView.FromDictionary(parameters)));
        await Settle();
    }

    public Task<Node> Tree(int componentId) => Dispatcher.InvokeAsync(() =>
    {
        var root = new Node("#component") { Component = GetComponentState(componentId).Component };
        var frames = GetCurrentRenderTreeFrames(componentId);
        Walk(frames.Array, 0, frames.Count, root);
        return root;
    });

    private void Walk(RenderTreeFrame[] frames, int start, int end, Node parent)
    {
        for (var i = start; i < end; i++)
        {
            ref var frame = ref frames[i];
            switch (frame.FrameType)
            {
                case RenderTreeFrameType.Element:
                    {
                        var node = new Node(frame.ElementName);
                        var last = i + frame.ElementSubtreeLength;
                        var j = i + 1;
                        for (; j < last && frames[j].FrameType == RenderTreeFrameType.Attribute; j++)
                        {
                            if (frames[j].AttributeEventHandlerId != 0) node.Events[frames[j].AttributeName] = frames[j].AttributeEventHandlerId;
                            // Ein Attribut ohne Wert (hidden, value="") steht im Render-Baum als true und im Browser als leere Zeichenkette.
                            else node.Attributes[frames[j].AttributeName] = frames[j].AttributeValue is true ? string.Empty : frames[j].AttributeValue?.ToString();
                        }
                        Walk(frames, j, last, node);
                        parent.Children.Add(node);
                        i = last - 1;
                        break;
                    }
                case RenderTreeFrameType.Region:
                    Walk(frames, i + 1, i + frame.RegionSubtreeLength, parent);
                    i += frame.RegionSubtreeLength - 1;
                    break;
                case RenderTreeFrameType.Component:
                    {
                        var node = new Node("#component") { Component = GetComponentState(frame.ComponentId).Component };
                        var childFrames = GetCurrentRenderTreeFrames(frame.ComponentId);
                        Walk(childFrames.Array, 0, childFrames.Count, node);
                        parent.Children.Add(node);
                        i += frame.ComponentSubtreeLength - 1;
                        break;
                    }
                case RenderTreeFrameType.Text:
                    parent.Children.Add(new Node("#text") { Content = frame.TextContent });
                    break;
                case RenderTreeFrameType.Markup:
                    // Statisches Markup einer Razor-Datei (Beschriftungen, Hinweise) wird zu Knoten wie jedes andere Element.
                    Markup.Parse(frame.MarkupContent, parent);
                    break;
            }
        }
    }

    public async Task Dispatch(Node node, string eventName, EventArgs args)
    {
        if (!node.Events.TryGetValue(eventName, out var handlerId))
            throw new InvalidOperationException($"<{node.Name}> hat kein {eventName}-Ereignis.");
        await Dispatcher.InvokeAsync(() => DispatchEventAsync(handlerId, null, args));
        await Settle();
    }

    /// <summary>Lässt ausstehende Renderzyklen und Folgeaufgaben durchlaufen.</summary>
    public async Task Settle()
    {
        for (var i = 0; i < 5; i++)
        {
            await Task.Delay(20);
            await Dispatcher.InvokeAsync(() => { });
        }
    }

    public async Task WaitFor(Func<bool> condition, string what)
    {
        for (var i = 0; i < 200; i++)
        {
            if (condition()) return;
            await Settle();
        }
        throw new TimeoutException($"Zeitüberschreitung: {what}");
    }
}

sealed class Node(string name)
{
    public string Name { get; } = name;
    public string? Content { get; init; }
    public IComponent? Component { get; init; }
    public Dictionary<string, string?> Attributes { get; } = [];
    public Dictionary<string, ulong> Events { get; } = [];
    public List<Node> Children { get; } = [];

    public string? Attr(string name) => Attributes.TryGetValue(name, out var v) ? v : null;
    public bool HasClass(string cls) => (Attr("class") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(cls);
    public string Text() => Content ?? string.Concat(Children.Select(c => c.Text()));
    public bool IsButton(string text) => Name == "button" &&
        ((Attr("id") is "confirm-ok" or "confirm-cancel" && Text().Trim() == text) ||
         All(c => c.HasClass("rz-button-text")).Any(c => c.Text().Trim() == text));
    public Node? ById(string id) => All(n => n.Attr("id") == id).FirstOrDefault();

    public IEnumerable<Node> All(Func<Node, bool> predicate)
    {
        foreach (var child in Children)
        {
            if (predicate(child)) yield return child;
            foreach (var match in child.All(predicate)) yield return match;
        }
    }
}

/// <summary>Liest statisches Markup in Knoten und prüft Regeln, die für jedes Markup gelten.</summary>
static partial class Markup
{
    private static readonly HashSet<string> VoidElements = ["area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "source", "track", "wbr"];

    public static void Parse(string html, Node parent)
    {
        var open = new Stack<Node>();
        var current = parent;
        var position = 0;
        foreach (Match tag in Tag().Matches(html))
        {
            if (tag.Index > position) current.Children.Add(new Node("#text") { Content = WebUtility.HtmlDecode(html[position..tag.Index]) });
            position = tag.Index + tag.Length;
            if (!tag.Groups["name"].Success) continue; // Kommentar

            var name = tag.Groups["name"].Value.ToLowerInvariant();
            if (tag.Groups["close"].Success)
            {
                while (open.Count > 0 && open.Pop().Name != name) { }
                current = open.Count > 0 ? open.Peek() : parent;
                continue;
            }

            var node = new Node(name);
            foreach (Match attribute in Attribute().Matches(tag.Groups["attrs"].Value))
                node.Attributes[attribute.Groups["n"].Value] = attribute.Groups["v"].Success ? WebUtility.HtmlDecode(attribute.Groups["v"].Value) : string.Empty;
            current.Children.Add(node);
            if (!tag.Groups["self"].Success && !VoidElements.Contains(name))
            {
                open.Push(node);
                current = node;
            }
        }
        if (position < html.Length) current.Children.Add(new Node("#text") { Content = WebUtility.HtmlDecode(html[position..]) });
    }

    /// <summary>Text einer Beschriftung ohne das Pflichtfeld-Sternchen.</summary>
    public static string LabelText(Node label) => Regex.Replace(label.Text(), @"\s+", " ").Replace("*", string.Empty).Trim();

    /// <summary>Eingabefelder ohne <c>label for</c> mit Text.</summary>
    public static List<string> FieldsWithoutLabel(Node scope)
    {
        var labels = scope.All(n => n.Name == "label" && LabelText(n).Length > 0).Select(n => n.Attr("for")).ToHashSet();
        return scope.All(n => n.Name is "input" or "select" or "textarea").Where(n => n.Attr("id") is null || !labels.Contains(n.Attr("id"))).Select(n => n.Attr("name") ?? n.Name).ToList();
    }

    public static List<string> PositiveTabIndexes(Node scope) =>
        scope.All(n => int.TryParse(n.Attr("tabindex"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index > 0).Select(n => $"<{n.Name} tabindex={n.Attr("tabindex")}>").ToList();

    [GeneratedRegex("""<!--.*?-->|<(?<close>/)?(?<name>[A-Za-z][A-Za-z0-9-]*)(?<attrs>(?:\s+[^\s=<>/]+(?:\s*=\s*(?:"[^"]*"|'[^']*'|[^\s"'>]+))?)*)\s*(?<self>/)?>""", RegexOptions.Singleline)]
    private static partial Regex Tag();

    [GeneratedRegex("""(?<n>[^\s=<>/]+)(?:\s*=\s*(?:"(?<v>[^"]*)"|'(?<v>[^']*)'|(?<v>[^\s"'>]+)))?""", RegexOptions.Singleline)]
    private static partial Regex Attribute();
}

sealed class Checks
{
    // Jede Suite hat ihre eigene Pflichtliste: Jede dieser IDs braucht mindestens eine Prüfung, sonst endet der Lauf mit Fehler.
    // Die Beispiele der Pakete P1, P2, P3, P4, P5 und P6 tragen ihr Paketkennzeichen; die bloßen IDs gehören Issue #36 (Paket „P36“).
    public static readonly string[] P36Ids = ["AC1", "AC2", "AC3", "AC4", "AC5", "AC6", "E1", "E2", "E3", "E4", "E5", "E6", "E7", "E8", "E9", "E10", "E11", "E12"];
    private static readonly string[] P6Ids = ["P6-E1", "P6-E2", "P6-E3", "P6-E4", "P6-E5", "P6-E6", "P6-K1", "P6-K2", "P6-K3", "P6-K4"];
    private static readonly string[] P5Ids = ["P5-E1", "P5-E2", "P5-E3", "P5-E4", "P5-E5", "P5-E6", "P5-E7", "P5-E8", "P5-E9", "P5-K1", "P5-K2", "P5-K3", "P5-K4", "P5-K5"];
    private static readonly string[] P4Examples = ["P4-E1", "P4-E2", "P4-E3", "P4-E4", "P4-E5", "P4-E6", "P4-E7", "P4-E8", "P4-E9", "P4-E10", "P4-E11"];
    private static readonly string[] P4Ids = [.. P4Examples, "P4-K1", "P4-K2", "P4-K3", "P4-K4"];
    private static readonly (string Name, string[] Ids)[] Suites =
    [
        ("P1 und Pilot", ["P1-E1", "P1-E2", "P1-E3", "P1-E4", "P1-E5", "P1-E6", "P1-E7", "P1-K1", "P1-K2", "P1-K3", "P1-K4", "P1-K8", "Pilot-AC1", "Pilot-AC2", "Pilot-AC3"]),
        ("P2", ["P2-K1", "P2-K2", "P2-K3", "P2-K4", "P2-K5",
            "P2-E1", "P2-E2", "P2-E3", "P2-E4", "P2-E5", "P2-E6", "P2-E7", "P2-E8", "P2-E9", "P2-E10", "P2-E11", "P2-E12"]),
        ("P3", ["P3-K3", "P3-K6", "P3-E6"]),
        ("P4", P4Ids),
        ("P6", P6Ids),
        ("P5", P5Ids),
        ("P36", P36Ids),
        ("#41", StreetPageExamples.Ids),
        ("#50", ConnectionLogExamples.Ids)
    ];

    // Unerwarteter Abbruch eines Abschnitts; gehört zu keiner Suite und ist immer ein Fehler.
    private const string AbortId = "RUN";

    private readonly List<(string Id, string Check, bool Ok, string Detail, string Package)> _results = [];

    /// <summary>Das Paket, dessen Fälle gerade laufen. Jede Prüfung merkt es sich.</summary>
    public string Package { get; set; } = "P1";

    public void That(string id, string check, bool ok, string? detail = null)
    {
        _results.Add((id, check, ok, detail ?? string.Empty, Package));
        Console.WriteLine($"{(ok ? "PASS" : "FAIL")} [{id}] {check}{(ok ? string.Empty : $" -- {detail}")}");
    }

    public void Fail(string id, string detail) => That(id, "Durchlauf", false, detail);

    public int Report()
    {
        foreach (var id in Suites.SelectMany(s => s.Ids).Where(id => _results.All(r => r.Id != id)).ToList())
            That(id, "Mindestens eine Prüfung für diese ID", false, "keine Prüfung gelaufen");
        foreach (var id in _results.Select(r => r.Id).Distinct().Where(id => id != AbortId && Suites.All(s => !s.Ids.Contains(id))).ToList())
            That(id, "Die ID gehört zu einer Suite", false, "unbekannte ID");

        // Die IDs der Pakete P6, P5 und P4 sind nur mit ihren Fällen belegt, und kein Fall eines anderen Pakets läuft unter ihnen.
        (List<string> Foreign, List<string> Unused) Own(string[] ids, string package) =>
            (_results.Where(r => r.Id != AbortId && ids.Contains(r.Id) != (r.Package == package)).Select(r => $"[{r.Id}] {r.Check} ({r.Package})").ToList(),
            ids.Where(id => !_results.Any(r => r.Id == id && r.Package == package)).ToList());
        var p6 = Own(P6Ids, "P6");
        var p5 = Own(P5Ids, "P5");
        var issue41 = Own(StreetPageExamples.Ids, StreetPageExamples.Package);
        var p4 = Own(P4Ids, "P4");
        Package = "P6";
        That("P6-K4", "Jede der zehn IDs des Pakets P6 (P6-E1 bis P6-E6, P6-K1 bis P6-K4) ist mindestens einmal und nur mit Fällen des Pakets P6 belegt; die Beispiele des Pakets P1 laufen als P1-E1 bis P1-E7",
            p6.Foreign.Count == 0 && p6.Unused.Count == 0 && P6Ids.Length == 10, $"fremd: {string.Join(" | ", p6.Foreign)}; ohne Prüfung: {string.Join(", ", p6.Unused)}");
        Package = "P5";
        That("P5-K5", "Jede der vierzehn IDs des Pakets P5 (P5-E1 bis P5-E9, P5-K1 bis P5-K5) ist mindestens einmal und nur mit Fällen des Pakets P5 belegt; die gleichnamigen Beispiele der anderen Pakete laufen mit Paketkennzeichen",
            p5.Foreign.Count == 0 && p5.Unused.Count == 0 && P5Ids.Length == 14, $"fremd: {string.Join(" | ", p5.Foreign)}; ohne Prüfung: {string.Join(", ", p5.Unused)}");
        var p36 = Own(P36Ids, "P36");
        Package = "P36";
        That("AC5", "Kennzeichen: Die bloßen IDs AC1 bis AC6 und E1 bis E12 sind jede mindestens einmal und nur mit Fällen von Issue #36 belegt",
            p36.Foreign.Count == 0 && p36.Unused.Count == 0 && P36Ids.Length == 18, $"fremd: {string.Join(" | ", p36.Foreign)}; ohne Prüfung: {string.Join(", ", p36.Unused)}");
        Package = StreetPageExamples.Package;
        That("I41-AC4", "Jede der vier IDs von Issue #41 (I41-AC1 bis I41-AC4) ist mindestens einmal und nur mit den Straßenprüfungen von #41 belegt; die Prüfungen des Pilots aus Issue #9 laufen als Pilot-AC1 bis Pilot-AC3",
            issue41.Foreign.Count == 0 && issue41.Unused.Count == 0 && StreetPageExamples.Ids.Length == 4, $"fremd: {string.Join(" | ", issue41.Foreign)}; ohne Prüfung: {string.Join(", ", issue41.Unused)}");
        Package = "P4";
        That("P4-K4", "Jede der fünfzehn IDs des Pakets P4 (P4-E1 bis P4-E11, P4-K1 bis P4-K4) ist mindestens einmal und nur mit Fällen des Pakets P4 belegt; die Beispiele der anderen Pakete laufen mit Paketkennzeichen",
            p4.Foreign.Count == 0 && p4.Unused.Count == 0 && P4Ids.Length == 15, $"fremd: {string.Join(" | ", p4.Foreign)}; ohne Prüfung: {string.Join(", ", p4.Unused)}");

        var failed = _results.Count(r => !r.Ok);
        foreach (var suite in Suites)
            Console.WriteLine($"Prüfungen je ID ({suite.Name}): {string.Join(", ", suite.Ids.Select(id => $"{id}: {_results.Count(r => r.Id == id)}"))}");
        var perSuite = string.Join(", ", Suites.Select(s => $"{s.Name}: {_results.Count(r => s.Ids.Contains(r.Id))}"));
        Console.WriteLine(failed == 0
            ? $"CTM-Durchlauf grün: {_results.Count} Prüfungen ({perSuite})."
            : $"CTM-Durchlauf rot: {failed} von {_results.Count} Prüfungen abweichend ({perSuite}).");
        if (failed != 0 || _results.Count == 0) return 1;
        if (Environment.GetEnvironmentVariable("CTM_EVIDENCE_DIRECTORY") is { Length: > 0 } directory)
            WriteEvidence(directory);
        return 0;
    }

    private void WriteEvidence(string directory)
    {
        var head = Environment.GetEnvironmentVariable("CTM_EVIDENCE_HEAD");
        if (head is null || !Regex.IsMatch(head, "^[a-f0-9]{40}$"))
            throw new InvalidOperationException("Evidence requires the tested commit.");

        Directory.CreateDirectory(directory);
        var items = EvidenceItems().Select(item =>
        {
            File.WriteAllLines(Path.Combine(directory, item.File), item.Lines);
            return new { id = item.Id, criterion = item.Criterion, kind = "log", file = item.File };
        }).ToArray();
        File.WriteAllText(Path.Combine(directory, "evidence.json"),
            System.Text.Json.JsonSerializer.Serialize(new { schema = 1, head, items }));
    }

    /// <summary>
    /// Die Einträge des Nachweises: je Kennung des Laufs ein Kriterium mit eigener Datei und den Zeilen seiner Prüfungen.
    /// Die Beispiele heißen in jedem Paket E1, E2, …: Jede Kennung steht im Nachweis so wie im Lauf. Die Beispiele der
    /// Pakete P1, P2, P3, P4, P5 und P6 tragen die Kennung ihres Pakets, die bloßen E1 bis E12 gehören Issue #36.
    /// </summary>
    private List<(string Id, string Criterion, string File, List<string> Lines)> EvidenceItems() =>
        _results.GroupBy(result => result.Id).Select(group =>
        {
            var criterion = group.Key;
            var id = criterion.ToLowerInvariant();
            return (id, criterion, id + ".log", group.Select(result => $"PASS [{criterion}] {result.Check}").ToList());
        }).ToList();

    /// <summary>
    /// Belegt im Lauf selbst, auch ohne die Umgebungsvariablen der CI, was der Nachweis welchem Kriterium zuordnet:
    /// „E6“ weist allein den Test von Issue #36 aus, die gleichnamigen Beispiele aus P1, P2, P3, P4, P5 und P6 bleiben getrennt.
    /// </summary>
    public void EvidenceKeepsExamplesApart()
    {
        var items = EvidenceItems();
        bool Holds(string criterion, string package) =>
            items.Where(item => item.Criterion == criterion).ToList() is [var entry] && entry.Lines.Count > 0
            && _results.Where(result => result.Id == criterion).All(result => result.Package == package)
            && entry.Lines.SequenceEqual(_results.Where(result => result.Id == criterion).Select(result => $"PASS [{criterion}] {result.Check}"))
            && entry.Id == criterion.ToLowerInvariant() && entry.File == criterion.ToLowerInvariant() + ".log";

        // Die Prüfungen der Zuordnung laufen unter P3-K6, damit unter „P3-E6“ nur die Zeilen des Beispiels selbst stehen.
        var package = Package;
        Package = "P3";
        var e6 = Holds("E6", "P36") && Holds("P5-E6", "P5") && Holds("P6-E6", "P6");
        var packages = Holds("P1-E6", "P1") && Holds("P2-E6", "P2") && Holds("P3-E6", "P3") && Holds("P4-E6", "P4");
        var bare = items.Where(item => Regex.IsMatch(item.Criterion, @"^E\d+$")).Select(item => item.Criterion).Order(StringComparer.Ordinal).ToList();
        var unique = items.Select(item => item.Id).Distinct().Count() == items.Count
            && items.Select(item => item.File).Distinct(StringComparer.OrdinalIgnoreCase).Count() == items.Count
            && items.Select(item => item.Criterion).Distinct().Count() == items.Count;
        That("P3-K6", "Nachweis: „E6“ enthält ausschließlich die Zeilen von Issue #36 (e6.log), „P5-E6“ nur die des P5-Tests, „P6-E6“ nur die des P6-Tests; das Beispiel des Pakets P3 steht unter keinem davon", e6,
            string.Join(" | ", items.Where(item => item.Criterion is "E6" or "P5-E6" or "P6-E6").SelectMany(item => item.Lines)));
        That("P3-K6", "Nachweis: Die gleichnamigen Beispiele aus P1, P2, P3, P4, P5 und P6 stehen mit ihren eigenen Zeilen unter ihrem Paketkennzeichen; ohne Paket stehen allein E1 bis E12 von Issue #36",
            packages && bare.SequenceEqual(P36Ids.Where(id => id.StartsWith('E')).Order(StringComparer.Ordinal)), string.Join(", ", bare));
        That("P3-K6", "Nachweis: Kennung, Kriterium und Dateiname sind je Eintrag eindeutig", unique, string.Join(", ", items.Select(item => $"{item.Id}={item.File}")));

        // Issue #41: I41-AC1 bis I41-AC4 weisen allein die Straßenprüfungen aus, der Pilot aus Issue #9 steht unter Pilot-AC1 bis Pilot-AC3.
        var streets = StreetPageExamples.Ids.All(id => Holds(id, StreetPageExamples.Package));
        var pilot = new[] { "Pilot-AC1", "Pilot-AC2", "Pilot-AC3" }.All(id => Holds(id, "P1"));
        var acs = items.Where(item => Regex.IsMatch(item.Criterion, @"^AC\d+$")).Select(item => item.Criterion).Order(StringComparer.Ordinal).ToList();
        Package = StreetPageExamples.Package;
        That("I41-AC4", "Nachweis: I41-AC1 bis I41-AC4 enthalten ausschließlich die Zeilen der Straßenprüfungen von #41, je in i41-ac1.log bis i41-ac4.log; die Prüfungen des Pilots aus Issue #9 stehen unter Pilot-AC1 bis Pilot-AC3",
            streets && pilot && acs.SequenceEqual(P36Ids.Where(id => id.StartsWith('A'))), string.Join(", ", acs));

        Package = "P4";
        var notP4 = P4Examples.Where(example => !Holds(example, "P4")).ToList();
        That("P4-K4", "Nachweis: P4-E1 bis P4-E11 enthalten nur die zugehörigen Prüfungen der Zettelverteilung",
            notP4.Count == 0, string.Join(", ", notP4));
        Package = package;
    }
}

/// <summary>Ersetzt den Browser: JavaScript-Aufrufe liefern Standardwerte und werden mitgeschrieben.</summary>
sealed class PilotJsRuntime : IJSRuntime
{
    public List<(string Identifier, object?[] Arguments)> Calls { get; } = [];

    /// <summary>Ziele des Fokushelfers in der Reihenfolge der Aufrufe.</summary>
    public List<string> FocusCalls => Calls.Where(c => c.Identifier == "ctmForm.focus").Select(c => c.Arguments.FirstOrDefault()?.ToString() ?? string.Empty).ToList();
    public string? LastFocus => FocusCalls.LastOrDefault();

    /// <summary>
    /// Steht in der P5-Suite für die Browserfunktion <c>ctmAccount.signIn</c>: bekommt die Formularfelder und liefert
    /// Status und Endadresse der echten HTTP-Anfrage an den Testhost.
    /// </summary>
    public Func<Dictionary<string, string>, Task<object>>? SignIn { get; set; }

    public int SignInCalls => Calls.Count(c => c.Identifier == "ctmAccount.signIn");

    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => Record<TValue>(identifier, args);
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => Record<TValue>(identifier, args);

    private ValueTask<TValue> Record<TValue>(string identifier, object?[]? args)
    {
        Calls.Add((identifier, args ?? []));
        if (identifier == "ctmAccount.signIn" && SignIn is not null) return new(Bridge<TValue>(SignIn, args![0]));
        // Radzen fragt bei der ersten Darstellung die Größe des Diagramms über JavaScript ab.
        if (identifier == "Radzen.createChart")
            return new(JsonSerializer.Deserialize<TValue>("""{"width": 420, "height": 240}""", JsonSerializerOptions.Web)!);
        return new(Result<TValue>());
    }

    // Wie an der echten Grenze zum Browser gehen Argument und Ergebnis als JSON hinüber.
    private static async Task<TValue> Bridge<TValue>(Func<Dictionary<string, string>, Task<object>> signIn, object? fields)
    {
        var result = await signIn(JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(fields, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!);
        return JsonSerializer.Deserialize<TValue>(JsonSerializer.Serialize(result, JsonSerializerOptions.Web), JsonSerializerOptions.Web)!;
    }

    internal static TValue Result<TValue>() =>
        typeof(TValue) == typeof(IJSObjectReference) ? (TValue)(object)new PilotJsObject() : default!;
}

sealed class PilotJsObject : IJSObjectReference
{
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args) => new(PilotJsRuntime.Result<TValue>());
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>Ersetzt die Navigation des Browsers: merkt sich jede Navigation und meldet den Ortswechsel.</summary>
sealed class PilotNavigationManager : NavigationManager
{
    public List<(string Uri, bool ForceLoad)> Navigations { get; } = [];

    public PilotNavigationManager() : this("http://localhost/") { }

    public PilotNavigationManager(string baseUri) => Initialize(baseUri, baseUri);

    /// <summary>
    /// P5-Suite: Eine Navigation mit Neuladen verlässt die Seite. Die Sitzung merkt sie sich nur; der Test folgt ihr
    /// mit einem neuen Seitenaufruf, wie es der Browser tut.
    /// </summary>
    public bool ForceLoadLeavesPage { get; init; }

    /// <summary>Setzt die Adresse, als hätte der Nutzer einen Menüpunkt gewählt.</summary>
    public void Place(string relativeAddress)
    {
        Uri = ToAbsoluteUri(relativeAddress).ToString();
        NotifyLocationChanged(isInterceptedLink: true);
    }

    protected override void NavigateToCore(string uri, NavigationOptions options)
    {
        if (options.ForceLoad && ForceLoadLeavesPage)
        {
            Navigations.Add((ToAbsoluteUri(uri).ToString(), true));
            return;
        }

        Uri = ToAbsoluteUri(uri).ToString();
        Navigations.Add((Uri, options.ForceLoad));
        NotifyLocationChanged(isInterceptedLink: false);
    }
}

/// <summary>Die Anfrage, in der der Fachdienst ohne angemeldete Blazor-Sitzung handelt: angemeldet als <see cref="Store.Acting"/>.</summary>
sealed class PilotHttpContextAccessor : IHttpContextAccessor
{
    public HttpContext? HttpContext
    {
        get => Store.Acting is { } name ? new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, name)], "Pilot")) } : null;
        set { }
    }
}

/// <summary>Sammelt Logzeilen der App im Speicher, unabhängig von der Protokollstufe der Konsole.</summary>
sealed class LogCollector(List<string> lines) : ILoggerProvider
{
    public ILogger CreateLogger(string categoryName) => new Collector(lines);

    public void Dispose() { }

    private sealed class Collector(List<string> lines) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (lines) lines.Add(formatter(state, exception));
        }
    }
}
