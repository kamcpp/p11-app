// The sign-in page (kam: sign in, no sign-up for now): the server (the plane by default, ADR-0293), P11's
// credentials, the button working while it waits, P11's refusal shown.
using UnityEngine;
using UnityEngine.UIElements;

public sealed class SignInPage : VisualElement
{
    public SignInPage(P11App app, string server)
    {
        AddToClassList("signin");
        var card = new VisualElement();
        card.AddToClassList("signin-card");
        var mark = new VisualElement();
        mark.AddToClassList("wordmark");
        mark.style.backgroundImage = Resources.Load<Texture2D>("P11/wordmark");
        card.Add(mark);
        TextField Field(string label, string value, bool password = false)
        {
            var l = new Label(label);
            l.AddToClassList("field-label");
            card.Add(l);
            var f = new TextField { value = value, isPasswordField = password };
            // a phone's keyboard as typed: no first capital, no corrections (kam: "the keyboard does not let me start with lower case")
            f.autoCorrection = false;
            if (!password) f.keyboardType = TouchScreenKeyboardType.EmailAddress;
            card.Add(f);
            return f;
        }
        // the plane or the local stack (kam: "show the local and remote servers both in a combo box")
        var serverLabel = new Label("Server");
        serverLabel.AddToClassList("field-label");
        card.Add(serverLabel);
        var servers = P11App.Servers;
        if (!servers.Contains(server)) servers.Add(server);
        var serverField = new DropdownField(servers, server);
        serverField.AddToClassList("server-choice");
        card.Add(serverField);
        var login = Field("Email or username", "");
        var password = Field("Password", "", true);
        var error = new Label();
        error.AddToClassList("error");
        var signIn = new Button { text = "Sign in" };
        signIn.AddToClassList("button");
        async void Go()
        {
            if (!signIn.enabledSelf) return;
            signIn.SetEnabled(false);
            signIn.text = "Signing in…";
            error.text = "";
            var refused = await app.SignIn(serverField.value, login.value, password.value);
            if (refused != null)
            {
                error.text = refused;
                signIn.SetEnabled(true);
                signIn.text = "Sign in";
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
        Add(card);
        // (not on a phone, whose keyboard would open over the page at once)
        if (!Phone.On) login.schedule.Execute(() => login.Focus());
    }
}
