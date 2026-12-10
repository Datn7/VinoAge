using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using VinoAge.Auth;

namespace VinoAge.UI
{
    /// <summary>Drives the VR login / registration window.</summary>
    public class LoginController : MonoBehaviour
    {
        const string LastUserKey = "vinoage.lastUser";

        [Header("Backend")]
        [SerializeField] AuthServiceMode authServiceMode = AuthServiceMode.Mock;
        [SerializeField] string baseUrl = "http://localhost:5000";
        [Tooltip("Scene loaded after a successful login (must be in Build Settings).")]
        [SerializeField] string nextScene = "CharacterSelect";

        [Header("Panels")]
        [SerializeField] GameObject loginPanel;
        [SerializeField] GameObject registerPanel;

        [Header("Login")]
        [SerializeField] TMP_InputField loginUsername;
        [SerializeField] TMP_InputField loginPassword;
        [SerializeField] Toggle rememberToggle;
        [SerializeField] Button loginButton;
        [SerializeField] Button openRegisterButton;
        [SerializeField] Button exitButton;

        [Header("Register")]
        [SerializeField] TMP_InputField registerUsername;
        [SerializeField] TMP_InputField registerEmail;
        [SerializeField] TMP_InputField registerPassword;
        [SerializeField] TMP_InputField registerConfirm;
        [SerializeField] Button registerButton;
        [SerializeField] Button backButton;

        [Header("Shared")]
        [SerializeField] TMP_Text statusText;
        [SerializeField] VRKeyboard keyboard;
        [SerializeField] Canvas[] worldCanvases;

        IAuthService auth;
        bool busy;
        TMP_InputField[] loginFields, registerFields;

        void Awake()
        {
            auth = authServiceMode == AuthServiceMode.Http
                ? new HttpAuthService(baseUrl)
                : new MockAuthService();

            loginFields = new[] { loginUsername, loginPassword };
            registerFields = new[] { registerUsername, registerEmail, registerPassword, registerConfirm };

            keyboard.Register(loginUsername, "Username");
            keyboard.Register(loginPassword, "Password");
            keyboard.Register(registerUsername, "Username");
            keyboard.Register(registerEmail, "E-mail");
            keyboard.Register(registerPassword, "Password");
            keyboard.Register(registerConfirm, "Confirm password");
            keyboard.NextRequested += f => FocusNext(f);
            keyboard.Submitted += OnFieldSubmitted;

            foreach (var f in loginFields) f.onSubmit.AddListener(_ => OnFieldSubmitted(f));
            foreach (var f in registerFields) f.onSubmit.AddListener(_ => OnFieldSubmitted(f));

            loginButton.onClick.AddListener(() => _ = LoginAsync());
            registerButton.onClick.AddListener(() => _ = RegisterAsync());
            openRegisterButton.onClick.AddListener(ShowRegister);
            backButton.onClick.AddListener(ShowLogin);
            exitButton.onClick.AddListener(Quit);
        }

        void Start()
        {
            var cam = Camera.main;
            if (cam != null)
                foreach (var c in worldCanvases) c.worldCamera = cam;

            var last = PlayerPrefs.GetString(LastUserKey, "");
            loginUsername.text = last;
            rememberToggle.isOn = !string.IsNullOrEmpty(last);

            ShowLogin();
            if (authServiceMode == AuthServiceMode.Mock)
                SetStatus("Offline test mode: log in as  demo / demo123", UITheme.GoldDim);
        }

        // ------------------------------------------------------------------ navigation
        void ShowLogin()
        {
            loginPanel.SetActive(true);
            registerPanel.SetActive(false);
            SetStatus("", UITheme.Text);
            Focus(string.IsNullOrEmpty(loginUsername.text) ? loginUsername : loginPassword);
        }

        void ShowRegister()
        {
            loginPanel.SetActive(false);
            registerPanel.SetActive(true);
            foreach (var f in registerFields) f.text = "";
            SetStatus("", UITheme.Text);
            Focus(registerUsername);
        }

        void Focus(TMP_InputField f)
        {
            keyboard.SetTarget(f);
            f.Select();
        }

        TMP_InputField[] ActiveFields => registerPanel.activeSelf ? registerFields : loginFields;

        bool FocusNext(TMP_InputField current)
        {
            var fields = ActiveFields;
            int i = Array.IndexOf(fields, current);
            if (i < 0 || i + 1 >= fields.Length) return false;
            Focus(fields[i + 1]);
            return true;
        }

        void OnFieldSubmitted(TMP_InputField f)
        {
            if (FocusNext(f)) return;
            if (registerPanel.activeSelf) _ = RegisterAsync();
            else _ = LoginAsync();
        }

        // ------------------------------------------------------------------ actions
        async Task LoginAsync()
        {
            if (busy) return;
            var user = loginUsername.text.Trim();
            var pass = loginPassword.text;
            var err = AuthValidation.Username(user) ?? (string.IsNullOrEmpty(pass) ? "Enter your password" : null);
            if (err != null) { SetStatus(err, UITheme.Error); return; }

            var result = await Run("Connecting to the realm...", () => auth.LoginAsync(user, pass));
            if (result == null) return;
            if (!result.success) { SetStatus(result.error, UITheme.Error); loginPassword.text = ""; return; }

            if (rememberToggle.isOn) PlayerPrefs.SetString(LastUserKey, result.username);
            else PlayerPrefs.DeleteKey(LastUserKey);
            PlayerPrefs.Save();
            OnLoggedIn(result);
        }

        async Task RegisterAsync()
        {
            if (busy) return;
            var user = registerUsername.text.Trim();
            var email = registerEmail.text.Trim();
            var pass = registerPassword.text;
            var err = AuthValidation.Username(user) ?? AuthValidation.Email(email) ?? AuthValidation.Password(pass)
                      ?? (pass != registerConfirm.text ? "Passwords do not match" : null);
            if (err != null) { SetStatus(err, UITheme.Error); return; }

            var result = await Run("Creating your account...", () => auth.RegisterAsync(user, email, pass));
            if (result == null) return;
            if (!result.success) { SetStatus(result.error, UITheme.Error); return; }

            loginUsername.text = result.username;
            loginPassword.text = "";
            ShowLogin();
            SetStatus("Account created! Enter your password to log in.", UITheme.Success);
        }

        async Task<AuthResult> Run(string message, Func<Task<AuthResult>> call)
        {
            busy = true;
            SetInteractable(false);
            SetStatus(message, UITheme.Gold);
            try
            {
                return await call();
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("Unexpected error. Please try again.", UITheme.Error);
                return null;
            }
            finally
            {
                busy = false;
                if (this != null) SetInteractable(true);
            }
        }

        void OnLoggedIn(AuthResult result)
        {
            GameSession.Start(result);
            SetStatus($"Welcome, {result.username}!", UITheme.Success);

            if (!string.IsNullOrEmpty(nextScene) && Application.CanStreamedLevelBeLoaded(nextScene))
                SceneManager.LoadSceneAsync(nextScene);
            else
                SetStatus($"Welcome, {result.username}! (Character select comes in Phase 1)", UITheme.Success);
        }

        void SetInteractable(bool on)
        {
            foreach (var b in new[] { loginButton, openRegisterButton, registerButton, backButton })
                b.interactable = on;
            foreach (var f in loginFields) f.interactable = on;
            foreach (var f in registerFields) f.interactable = on;
        }

        void SetStatus(string msg, Color color)
        {
            statusText.text = msg;
            statusText.color = color;
        }

        static void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
