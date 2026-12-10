using System;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VinoAge.Auth;
using VinoAge.Online;
using VinoAge.Online.Net;

namespace VinoAge.UI
{
    /// <summary>
    /// The first screen: signs in with the Meta account (no passwords), then lets the player
    /// pick or create a character and enter the realm.
    /// </summary>
    public class LoginController : MonoBehaviour
    {
        const string LastCharacterKey = "vinoage.lastCharacter";

        static readonly string[] ProfessionNames = { "Vinewarden", "Qvevri Mystic", "Thornstalker" };
        static readonly string[] ProfessionBlurbs =
        {
            "Sword and shield of the vineyards. Strong armor, close combat.",
            "Clay-vessel sage. Spells of wine and earth from afar.",
            "Hunter of the thorned hills. Bow, speed and precision.",
        };

        [Header("Panels")]
        [SerializeField] GameObject signInPanel;
        [SerializeField] GameObject charactersPanel;
        [SerializeField] GameObject createPanel;

        [Header("Sign in")]
        [SerializeField] Button retryButton;
        [SerializeField] Button exitButton;

        [Header("Characters")]
        [SerializeField] Button[] slotButtons;
        [SerializeField] Button enterButton;
        [SerializeField] Button deleteButton;
        [SerializeField] Button charactersExitButton;

        [Header("Create")]
        [SerializeField] TMP_InputField nameField;
        [SerializeField] Button randomNameButton;
        [SerializeField] Button[] professionButtons;
        [SerializeField] TMP_Text professionText;
        [SerializeField] Button createButton;
        [SerializeField] Button backButton;

        [Header("Shared")]
        [SerializeField] TMP_Text statusText;
        [SerializeField] TMP_Text accountText;
        [SerializeField] VRKeyboard keyboard;
        [SerializeField] Canvas[] worldCanvases;

        CharacterSummary[] characters = Array.Empty<CharacterSummary>();
        int maxCharacters = 3, selected = -1, newProfession;
        bool busy, deleteArmed;

        void Awake()
        {
            keyboard.Register(nameField, "Character name");
            keyboard.Submitted += field => _ = CreateAsync();

            retryButton.onClick.AddListener(() => _ = SignInAsync());
            exitButton.onClick.AddListener(Quit);
            charactersExitButton.onClick.AddListener(Quit);
            for (int i = 0; i < slotButtons.Length; i++)
            {
                int slot = i;
                slotButtons[i].onClick.AddListener(() => OnSlot(slot));
            }
            enterButton.onClick.AddListener(() => _ = EnterAsync());
            deleteButton.onClick.AddListener(() => _ = DeleteAsync());

            randomNameButton.onClick.AddListener(() => nameField.text = NameForge.Make());
            for (int i = 0; i < professionButtons.Length; i++)
            {
                int p = i;
                professionButtons[i].onClick.AddListener(() => PickProfession(p));
            }
            createButton.onClick.AddListener(() => _ = CreateAsync());
            backButton.onClick.AddListener(ShowCharacters);
        }

        void Start()
        {
            var cam = Camera.main;
            if (cam != null)
                foreach (var c in worldCanvases) c.worldCamera = cam;

            Show(signInPanel);
            if (!string.IsNullOrEmpty(RealmClient.LoginReturnReason))
            {
                SetStatus(RealmClient.LoginReturnReason, UITheme.Error);
                RealmClient.LoginReturnReason = null;
            }
            if (GameSession.IsLoggedIn) _ = LoadCharactersAsync();
            else _ = SignInAsync();
        }

        // ------------------------------------------------------------------ sign in
        async Task SignInAsync()
        {
            if (busy) return;
            busy = true;
            retryButton.gameObject.SetActive(false);
            Show(signInPanel);
            try
            {
                var id = await MetaPlatform.SignInAsync(m => SetStatus(m, UITheme.Gold));
                if (id.error != null) { Fail(id.error); return; }

                SetStatus("Entering Kakheti...", UITheme.Gold);
                var login = await BackendClient.MetaLoginAsync(id.userId, id.nonce, id.displayName);
                if (!login.success) { Fail(login.error); return; }

                GameSession.SignIn(login.token, login.accountId, login.username);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Fail("Unexpected error. Please try again.");
                return;
            }
            finally { busy = false; }
            await LoadCharactersAsync();
        }

        void Fail(string error)
        {
            SetStatus(error, UITheme.Error);
            retryButton.gameObject.SetActive(true);
            Show(signInPanel);
        }

        // ------------------------------------------------------------------ characters
        async Task LoadCharactersAsync()
        {
            SetStatus("Loading your heroes...", UITheme.Gold);
            var list = await BackendClient.CharactersAsync();
            if (!list.success)
            {
                if (list.error != null && list.error.Contains("session")) GameSession.Clear();
                Fail(list.error);
                return;
            }
            characters = list.characters ?? Array.Empty<CharacterSummary>();
            maxCharacters = Mathf.Clamp(list.max, 1, slotButtons.Length);

            var last = PlayerPrefs.GetString(LastCharacterKey, "");
            selected = Array.FindIndex(characters, c => c.id == last);
            if (selected < 0 && characters.Length > 0) selected = 0;

            if (characters.Length == 0) ShowCreate();
            else ShowCharacters();
        }

        void ShowCharacters()
        {
            Show(charactersPanel);
            deleteArmed = false;
            accountText.text = $"Signed in as <color=#F5CC7A>{GameSession.Username}</color>";
            for (int i = 0; i < slotButtons.Length; i++)
            {
                var b = slotButtons[i];
                b.gameObject.SetActive(i < maxCharacters);
                var label = b.GetComponentInChildren<TMP_Text>();
                if (i < characters.Length)
                {
                    var c = characters[i];
                    label.text = $"{(i == selected ? "> " : "")}{c.name}   <size=75%><color=#B8946A>{ProfessionNames[Mathf.Clamp(c.profession, 0, 2)]}  Lv {c.level}</color></size>";
                }
                else label.text = "<color=#B8946A>+ Create a new hero</color>";
            }
            enterButton.interactable = selected >= 0;
            deleteButton.interactable = selected >= 0;
            deleteButton.GetComponentInChildren<TMP_Text>().text = "Delete";
            SetStatus(selected >= 0 ? $"Ready: {characters[selected].name}" : "", UITheme.Text);
        }

        void OnSlot(int slot)
        {
            if (busy) return;
            if (slot >= characters.Length) { ShowCreate(); return; }
            selected = slot;
            ShowCharacters();
        }

        async Task DeleteAsync()
        {
            if (busy || selected < 0) return;
            var c = characters[selected];
            if (!deleteArmed)
            {
                // Two presses: deleting a hero cannot be undone.
                deleteArmed = true;
                deleteButton.GetComponentInChildren<TMP_Text>().text = "Really delete?";
                SetStatus($"Press again to delete {c.name} forever.", UITheme.Error);
                return;
            }
            busy = true;
            SetStatus($"Deleting {c.name}...", UITheme.Gold);
            var r = await BackendClient.DeleteCharacterAsync(c.id);
            busy = false;
            if (!r.success) { SetStatus(r.error, UITheme.Error); return; }
            await LoadCharactersAsync();
        }

        async Task EnterAsync()
        {
            if (busy || selected < 0) return;
            busy = true;
            var c = characters[selected];
            PlayerPrefs.SetString(LastCharacterKey, c.id);
            PlayerPrefs.Save();
            GameSession.SelectCharacter(c.id, c.name, c.profession);
            SetInteractable(false);
            try
            {
                SetStatus("Finding the realm...", UITheme.Gold);
                var realm = await BackendClient.RealmAsync();
                if (!realm.success) { SetStatus(realm.error, UITheme.Error); return; }

                if (RealmClient.Instance == null) { SetStatus("Network is not set up in this scene", UITheme.Error); return; }
                SetStatus($"Entering the realm as {c.name}...", UITheme.Gold);
                var error = await RealmClient.Instance.JoinAsync(realm.host, realm.port);
                if (error != null) SetStatus(error, UITheme.Error);
                // On success RealmClient loads the world scene.
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                SetStatus("Unexpected error. Please try again.", UITheme.Error);
            }
            finally
            {
                busy = false;
                if (this != null) SetInteractable(true);
            }
        }

        // ------------------------------------------------------------------ create
        void ShowCreate()
        {
            Show(createPanel);
            if (string.IsNullOrEmpty(nameField.text)) nameField.text = NameForge.Make();
            PickProfession(newProfession);
            backButton.gameObject.SetActive(characters.Length > 0);
            keyboard.SetTarget(nameField);
            SetStatus("Choose a name and a profession.", UITheme.Text);
        }

        void PickProfession(int p)
        {
            newProfession = p;
            for (int i = 0; i < professionButtons.Length; i++)
            {
                var label = professionButtons[i].GetComponentInChildren<TMP_Text>();
                label.text = i == p ? $"<color=#F5CC7A>[ {ProfessionNames[i]} ]</color>" : ProfessionNames[i];
            }
            professionText.text = ProfessionBlurbs[p];
        }

        async Task CreateAsync()
        {
            if (busy || !createPanel.activeSelf) return;
            var name = nameField.text.Trim();
            if (name.Length < 3 || name.Length > 16 || !char.IsLetter(name[0]))
            {
                SetStatus("Name: 3-16 letters or digits, starting with a letter", UITheme.Error);
                return;
            }
            busy = true;
            SetStatus($"Creating {name}...", UITheme.Gold);
            var r = await BackendClient.CreateCharacterAsync(name, newProfession);
            busy = false;
            if (!r.success) { SetStatus(r.error, UITheme.Error); return; }

            PlayerPrefs.SetString(LastCharacterKey, r.character.id);
            nameField.text = "";
            await LoadCharactersAsync();
        }

        // ------------------------------------------------------------------ helpers
        void Show(GameObject panel)
        {
            signInPanel.SetActive(panel == signInPanel);
            charactersPanel.SetActive(panel == charactersPanel);
            createPanel.SetActive(panel == createPanel);
            keyboard.gameObject.SetActive(panel == createPanel);
        }

        void SetInteractable(bool on)
        {
            foreach (var b in slotButtons) b.interactable = on;
            enterButton.interactable = on && selected >= 0;
            deleteButton.interactable = on && selected >= 0;
        }

        void SetStatus(string msg, Color color)
        {
            statusText.text = msg;
            statusText.color = color;
        }

        static void Quit()
        {
            RealmClient.Instance?.Leave();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }

    /// <summary>Random hero names with a Georgian ring, for the "Random name" button.</summary>
    public static class NameForge
    {
        static readonly string[] Starts = { "Ta", "Ni", "Le", "Go", "Da", "Ke", "Ma", "Zu", "Sa", "Ia", "Ra", "Te", "Vak", "Mer", "Shot", "Lev", "Gio", "Nod" };
        static readonly string[] Mids = { "ri", "mu", "ra", "na", "li", "ta", "vi", "zo", "ke", "", "", "" };
        static readonly string[] Ends = { "ko", "na", "ri", "li", "uri", "ani", "eli", "ta", "do", "ia", "ika", "ati" };

        public static string Make()
        {
            var s = Starts[UnityEngine.Random.Range(0, Starts.Length)] + Mids[UnityEngine.Random.Range(0, Mids.Length)] +
                    Ends[UnityEngine.Random.Range(0, Ends.Length)];
            return s.Length > 16 ? s.Substring(0, 16) : s;
        }
    }
}
