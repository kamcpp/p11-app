// The server choices and initial selection come from the app. Keep the chosen address visible.
using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using P11.Protocol;
using UnityEngine;
using UnityEngine.UIElements;

public sealed class SignInPage : VisualElement
{
    public SignInPage(P11App app, string server, string message = null)
        : this(server, app?.SavedLogins, (url, user, secret) => app.SignIn(url, user, secret), message) { }

    internal SignInPage(string server, ITokenStore store, Func<string, string, string, Task<string>> submit,
        string message = null)
    {
        AddToClassList("signin");
        var scroll = new ScrollView { verticalScrollerVisibility = ScrollerVisibility.Hidden };
        scroll.AddToClassList("entry-scroll");
        Kit.KeepInputVisible(scroll);
        var stage = new VisualElement();
        stage.AddToClassList("entry-stage");
        scroll.Add(stage);
        Add(scroll);
        var art = new FootballArt(true);
        stage.Add(art);
        var card = new VisualElement();
        card.AddToClassList("signin-card");
        var mark = new VisualElement();
        mark.AddToClassList("wordmark");
        mark.style.backgroundImage = Resources.Load<Texture2D>("P11/wordmark");
        var brand = new VisualElement();
        brand.AddToClassList("entry-brand");
        var logo = new VisualElement();
        logo.AddToClassList("entry-logo");
        logo.style.backgroundImage = Resources.Load<Texture2D>("P11/mark");
        brand.Add(logo);
        brand.Add(mark);
        card.Add(brand);
        card.Add(Kit.Title("Sign in"));
        void AddField(Label label, VisualElement field)
        {
            label.AddToClassList("field-label");
            card.Add(SportsUI.Group("entry-field", label, field));
        }
        // the plane or the local stack (kam: "show the local and remote servers both in a combo box")
        var servers = P11App.Servers;
        var online = servers.Count > 1 ? servers[1] : null;
        if (!servers.Contains(server)) servers.Add(server);
        var serverField = new DropdownField(servers, server);
        string Kind(string url) => url == P11App.LocalServer ? "Local development" :
            url == online ? "P11 online" : "Saved address";
        var serverLabel = new Label($"Server · {Kind(server)}");
        serverField.formatListItemCallback = url => $"{Kind(url)} · {url}";
        serverField.tooltip = server;
        serverField.AddToClassList("server-choice");
        if (!Phone.On) AddField(serverLabel, serverField);
        var login = new TextField { autoCorrection = false, keyboardType = TouchScreenKeyboardType.EmailAddress };
        AddField(new Label("Email or username"), login);
        var password = new TextField { autoCorrection = false, isPasswordField = true };
        var reveal = new Button { name = "toggle-password", tooltip = "Show password" };
        reveal.AddToClassList("icon-button");
        reveal.generateVisualContent += context => DrawEye(context, !password.isPasswordField);
        void SetPasswordVisible(bool visible)
        {
            password.isPasswordField = !visible;
            reveal.tooltip = visible ? "Hide password" : "Show password";
            reveal.MarkDirtyRepaint();
        }
        reveal.clicked += () => SetPasswordVisible(password.isPasswordField);
        AddField(new Label("Password"), SportsUI.Group("password-input", password, reveal));
        var remember = new Toggle { name = "remember-password", text = "Remember password" };
        if (store != null)
        {
            remember.tooltip = "Save this login on this device. Uncheck to forget it.";
            remember.SetEnabled(false);
            card.AddToClassList("with-remember");
            card.Add(remember);
        }
        var error = new Label { enableRichText = false };
        error.name = "signin-error";
        error.AddToClassList("error");
        error.style.display = DisplayStyle.None;
        var signIn = Kit.Button("Sign in", null);
        void Explain(string text, TextField field = null)
        {
            error.text = text;
            error.style.display = DisplayStyle.Flex;
            field?.Focus();
            error.schedule.Execute(() => scroll.ScrollTo(error));
        }
        void ClearError() => error.style.display = DisplayStyle.None;
        string Endpoint() => (Phone.On ? P11App.PhoneServer : serverField.value).Trim().TrimEnd('/');
        string savedUser = null;
        int revision = 0;
        bool useSaved = false;
        void UseSaved(bool use)
        {
            useSaved = use;
            password.textEdition.placeholder = use ? "Saved password" : "";
            reveal.SetEnabled(!use);
            reveal.style.display = use ? DisplayStyle.None : DisplayStyle.Flex;
            if (use) SetPasswordVisible(false);
        }

        // Load just the username into the form. Never put a stored secret into a text field.
        async void LoadSaved()
        {
            if (store == null) return;
            int request = ++revision;
            string url = Endpoint();
            remember.SetEnabled(false);
            try
            {
                string user = await Task.Run(() => SavedLogin.Read(store, url).user);
                if (request != revision || panel == null) return;
                if (user == null || !string.IsNullOrEmpty(login.value) || !string.IsNullOrEmpty(password.value)) return;
                savedUser = user;
                login.SetValueWithoutNotify(user);
                remember.SetValueWithoutNotify(true);
                UseSaved(true);
            }
            catch (Exception)
            {
                if (request == revision) Explain("Couldn’t read saved sign-in details. Enter your password.");
            }
            finally
            {
                if (request == revision) remember.SetEnabled(true);
            }
        }
        // Unity may reattach the document while a keychain request is still in flight.
        RegisterCallback<AttachToPanelEvent>(_ =>
        {
            if (!remember.enabledSelf && signIn.enabledSelf) LoadSaved();
        });
        RegisterCallback<DetachFromPanelEvent>(_ => revision++);
        serverField.RegisterValueChangedCallback(e =>
        {
            serverField.tooltip = e.newValue;
            serverLabel.text = $"Server · {Kind(e.newValue)}";
            ClearError();
            login.SetValueWithoutNotify("");
            savedUser = null;
            password.SetValueWithoutNotify("");
            SetPasswordVisible(false);
            UseSaved(false);
            remember.SetValueWithoutNotify(false);
            LoadSaved();
        });
        login.RegisterValueChangedCallback(_ =>
        {
            ClearError();
            if (savedUser == null || login.value?.Trim() == savedUser) return;
            UseSaved(false);
            remember.SetValueWithoutNotify(false);
            savedUser = null;
        });
        password.RegisterValueChangedCallback(_ =>
        {
            ClearError();
            UseSaved(false);
        });
        remember.RegisterValueChangedCallback(async e =>
        {
            if (e.newValue || savedUser == null) return;
            var url = Endpoint();
            UseSaved(false);
            remember.SetEnabled(false);
            signIn.SetEnabled(false);
            serverField.SetEnabled(false);
            try
            {
                await Task.Run(() => SavedLogin.Forget(store, url));
                savedUser = null;
                ClearError();
            }
            catch (Exception)
            {
                remember.SetValueWithoutNotify(true);
                Explain("Couldn’t remove the saved password. Check device access and try again.");
            }
            finally
            {
                serverField.SetEnabled(true);
                remember.SetEnabled(true);
                signIn.SetEnabled(true);
            }
        });
        login.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                e.StopPropagation();
                password.Focus();
            }
        });
        async void Go()
        {
            if (!signIn.enabledSelf) return;
            if (string.IsNullOrWhiteSpace(login.value)) { Explain("Enter your email or username.", login); return; }
            if (!useSaved && string.IsNullOrEmpty(password.value)) { Explain("Enter your password.", password); return; }
            var restore = Kit.BeginWorking(signIn, "Signing in…");
            ClearError();
            SetPasswordVisible(false);
            serverField.SetEnabled(false);
            login.SetEnabled(false);
            password.SetEnabled(false);
            reveal.SetEnabled(false);
            remember.SetEnabled(false);
            ++revision;
            string url = Endpoint(), user = login.value.Trim(), secret = password.value;
            bool save = remember.value && !useSaved;
            if (useSaved)
            {
                try
                {
                    var saved = await Task.Run(() => SavedLogin.Read(store, url));
                    if (panel == null) return;
                    secret = saved.user == user ? saved.secret : null;
                }
                catch (Exception) { secret = null; }
            }
            string refused = string.IsNullOrEmpty(secret) ? "Saved password unavailable. Enter your password." :
                await submit(url, user, secret);
            if (refused != null)
            {
                serverField.SetEnabled(true);
                login.SetEnabled(true);
                password.SetEnabled(true);
                remember.SetEnabled(true);
                UseSaved(false);
                restore();
                Explain(refused);
                return;
            }
            password.SetValueWithoutNotify("");
            if (save)
            {
                try { await Task.Run(() => SavedLogin.Save(store, url, user, secret)); }
                catch (Exception) { Notices.Add("Signed in, but couldn’t save your password on this device.", error: true); }
            }
        }
        signIn.clicked += Go;
        // Enter in the password field signs in, as on the web
        password.RegisterCallback<KeyDownEvent>(e =>
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) Go();
        });
        card.Add(signIn);
        card.Add(error);
        if (!string.IsNullOrEmpty(message)) Explain(message);
        stage.Add(card);
        scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(e =>
        {
            float width = e.newRect.width, height = e.newRect.height;
            if (width <= 0 || height <= 0) return;
            bool shortWindow = height <= 440 && width >= 500;
            bool stacked = width < 800 && !shortWindow;
            stage.EnableInClassList("short-entry", shortWindow);
            float banner = stacked ? Mathf.Clamp(height - (Phone.On ? 298 : 372) - (store == null ? 0 : 32), 96, Mathf.Min(420, width * .88f)) : 0;
            stage.style.minHeight = height;
            stage.EnableInClassList("stacked", stacked);
            stage.EnableInClassList("compact-entry", height < 575);
            art.style.height = stacked ? new StyleLength(banner) : StyleKeyword.Auto;
            card.style.paddingTop = stacked ? banner - 50 : 0;
        });
        scroll.RegisterCallback<FocusInEvent>(e =>
        {
            var field = e.target as VisualElement;
            if (field != null && card.Contains(field))
                field.schedule.Execute(() => { if (field.panel != null) scroll.ScrollTo(field); });
        });
        // (not on a phone, whose keyboard would open over the page at once)
        if (!Phone.On) login.schedule.Execute(() => login.Focus());
    }

    static void DrawEye(MeshGenerationContext context, bool visible)
    {
        var pen = context.painter2D;
        var center = context.visualElement.contentRect.center;
        pen.strokeColor = context.visualElement.resolvedStyle.color;
        pen.lineWidth = 2;
        pen.lineCap = LineCap.Round;
        pen.lineJoin = LineJoin.Round;
        pen.BeginPath();
        pen.MoveTo(center + new Vector2(-10, 0));
        pen.BezierCurveTo(center + new Vector2(-5, -9), center + new Vector2(5, -9), center + new Vector2(10, 0));
        pen.BezierCurveTo(center + new Vector2(5, 9), center + new Vector2(-5, 9), center + new Vector2(-10, 0));
        pen.ClosePath();
        pen.Stroke();
        pen.BeginPath();
        pen.Arc(center, 3, 0, 360);
        pen.Stroke();
        if (!visible) return;
        pen.BeginPath();
        pen.MoveTo(center + new Vector2(-9, -9));
        pen.LineTo(center + new Vector2(9, 9));
        pen.Stroke();
    }
}

// One optional sign-in per server, separate from the session tokens cleared at sign-out.
internal static class SavedLogin
{
    static string Load(ITokenStore store, string url)
    {
        if (store is not KeychainTokenStore secure) return store.Load(url);
        if (!secure.TryLoad(url, out var value)) throw new InvalidOperationException();
        return value;
    }

    internal static (string user, string secret) Read(ITokenStore store, string url)
    {
        string json = Load(store, url);
        if (json == null) return default;
        var pair = JsonConvert.DeserializeObject<string[]>(json);
        if (pair?.Length != 2 || string.IsNullOrEmpty(pair[0]) || string.IsNullOrEmpty(pair[1]))
            throw new InvalidOperationException();
        return (pair[0], pair[1]);
    }

    internal static void Save(ITokenStore store, string url, string user, string secret)
    {
        string json = JsonConvert.SerializeObject(new[] { user, secret });
        store.Save(url, json);
        if (Load(store, url) != json) throw new InvalidOperationException();
    }

    internal static void Forget(ITokenStore store, string url)
    {
        store.Clear(url);
        if (Load(store, url) != null) throw new InvalidOperationException();
    }
}
