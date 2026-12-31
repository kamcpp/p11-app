// The server choices and initial selection come from the app. Keep the chosen address visible.
using UnityEngine;
using UnityEngine.UIElements;

public sealed class SignInPage : VisualElement
{
    public SignInPage(P11App app, string server, string message = null)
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
        serverField.RegisterValueChangedCallback(e =>
        {
            serverField.tooltip = e.newValue;
            serverLabel.text = $"Server · {Kind(e.newValue)}";
            ClearError();
        });
        login.RegisterValueChangedCallback(_ => ClearError());
        password.RegisterValueChangedCallback(_ => ClearError());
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
            if (string.IsNullOrEmpty(password.value)) { Explain("Enter your password.", password); return; }
            var restore = Kit.BeginWorking(signIn, "Signing in…");
            ClearError();
            SetPasswordVisible(false);
            serverField.SetEnabled(false);
            login.SetEnabled(false);
            password.SetEnabled(false);
            reveal.SetEnabled(false);
            var refused = await app.SignIn(Phone.On ? P11App.PhoneServer : serverField.value, login.value.Trim(), password.value);
            if (refused != null)
            {
                serverField.SetEnabled(true);
                login.SetEnabled(true);
                password.SetEnabled(true);
                reveal.SetEnabled(true);
                restore();
                Explain(refused);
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
            float banner = stacked ? Mathf.Clamp(height - (Phone.On ? 298 : 372), 96, Mathf.Min(420, width * .88f)) : 0;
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
