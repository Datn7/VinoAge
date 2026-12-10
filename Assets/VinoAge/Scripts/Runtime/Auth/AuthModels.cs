namespace VinoAge.Auth
{
    /// <summary>Who is signed in and which character they play. Lives across scene loads.</summary>
    public static class GameSession
    {
        /// <summary>Backend session token (from Meta sign-in).</summary>
        public static string Token { get; private set; }
        public static string AccountId { get; private set; }
        /// <summary>Meta display name of the account.</summary>
        public static string Username { get; private set; }

        public static string CharacterId { get; private set; }
        public static string CharacterName { get; private set; }
        public static int Profession { get; private set; }

        public static bool IsLoggedIn => !string.IsNullOrEmpty(Token);
        public static bool HasCharacter => !string.IsNullOrEmpty(CharacterId);

        public static void SignIn(string token, string accountId, string username)
        {
            Token = token;
            AccountId = accountId;
            Username = username;
            CharacterId = CharacterName = null;
        }

        public static void SelectCharacter(string id, string name, int profession)
        {
            CharacterId = id;
            CharacterName = name;
            Profession = profession;
        }

        public static void Clear()
        {
            Token = AccountId = Username = CharacterId = CharacterName = null;
        }
    }
}
