// The sign-in page (kam: sign in, no sign-up for now): the server (the plane by default, ADR-0293), P11's
// credentials, the button working while it waits, P11's refusal shown.
using UnityEngine;
using UnityEngine.UIElements;

public sealed class SignInPage : VisualElement
{
    public SignInPage(P11App app, string server)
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
        TextField Field(string label, string value, bool password = false)
        {
            var l = new Label(label);
            var f = new TextField { value = value, isPasswordField = password };
            // a phone's keyboard as typed: no first capital, no corrections (kam: "the keyboard does not let me start with lower case")
            f.autoCorrection = false;
            if (!password) f.keyboardType = TouchScreenKeyboardType.EmailAddress;
            AddField(l, f);
            return f;
        }
        // the plane or the local stack (kam: "show the local and remote servers both in a combo box"); a phone's is always
        // prompteleven.com, so nothing to choose (P11 todo 2.29)
        DropdownField serverField = null;
        if (!Phone.On)
        {
            var servers = P11App.Servers;
            if (!servers.Contains(server)) servers.Add(server);
            serverField = new DropdownField(servers, server);
            serverField.AddToClassList("server-choice");
            AddField(new Label("Server"), serverField);
        }
        var login = Field("Email or username", "");
        var password = Field("Password", "", true);
        var error = new Label();
        error.AddToClassList("error");
        error.style.display = DisplayStyle.None;
        var signIn = Kit.Button("Sign in", null);
        async void Go()
        {
            if (!signIn.enabledSelf) return;
            var restore = Kit.BeginWorking(signIn, "Signing in…");
            error.style.display = DisplayStyle.None;
            var refused = await app.SignIn(serverField?.value ?? P11App.PhoneServer, login.value, password.value);
            if (refused != null)
            {
                error.text = refused;
                error.style.display = DisplayStyle.Flex;
                error.schedule.Execute(() => scroll.ScrollTo(error));
                restore();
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
}
