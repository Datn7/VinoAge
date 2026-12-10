using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace VinoAge.Auth
{
    /// <summary>
    /// Offline auth for development: accounts are kept in PlayerPrefs on this device.
    /// A demo account (demo / demo123) always exists.
    /// </summary>
    public class MockAuthService : IAuthService
    {
        const string PrefsKey = "vinoage.mock.accounts";
        const int FakeLatencyMs = 600;

        [Serializable]
        class Account
        {
            public string id, username, email, salt, hash;
        }

        [Serializable]
        class Store
        {
            public List<Account> accounts = new List<Account>();
        }

        readonly Store store;

        public MockAuthService()
        {
            store = JsonUtility.FromJson<Store>(PlayerPrefs.GetString(PrefsKey, "")) ?? new Store();
            if (Find("demo") == null)
                Add("demo", "demo@vinoage.local", "demo123");
        }

        public async Task<AuthResult> LoginAsync(string username, string password)
        {
            await Task.Delay(FakeLatencyMs);
            var acc = Find(username);
            if (acc == null || acc.hash != Hash(password, acc.salt))
                return AuthResult.Fail("Wrong username or password");
            return Ok(acc);
        }

        public async Task<AuthResult> RegisterAsync(string username, string email, string password)
        {
            await Task.Delay(FakeLatencyMs);
            if (Find(username) != null)
                return AuthResult.Fail("That username is already taken");
            return Ok(Add(username, email, password));
        }

        Account Find(string username) =>
            store.accounts.Find(a => string.Equals(a.username, username, StringComparison.OrdinalIgnoreCase));

        Account Add(string username, string email, string password)
        {
            var salt = Guid.NewGuid().ToString("N");
            var acc = new Account
            {
                id = Guid.NewGuid().ToString("N"),
                username = username,
                email = email,
                salt = salt,
                hash = Hash(password, salt)
            };
            store.accounts.Add(acc);
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(store));
            PlayerPrefs.Save();
            return acc;
        }

        static AuthResult Ok(Account a) => new AuthResult
        {
            success = true,
            accountId = a.id,
            username = a.username,
            token = "mock-" + Guid.NewGuid().ToString("N")
        };

        static string Hash(string password, string salt)
        {
            using var sha = SHA256.Create();
            return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(salt + ":" + password)));
        }
    }
}
