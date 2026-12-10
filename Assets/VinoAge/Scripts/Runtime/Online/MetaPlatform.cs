using System;
using System.Threading.Tasks;
using Oculus.Platform;
using UnityEngine;

namespace VinoAge.Online
{
    /// <summary>
    /// Meta Quest sign-in: initialise the Platform SDK, check the player owns the game
    /// (required for the Store), then get a one-time user proof for the backend to verify.
    /// Outside a Quest (editor, desktop) a dev identity is used when the config allows it.
    /// </summary>
    public static class MetaPlatform
    {
        public class Identity
        {
            public string userId, nonce, displayName, error;
            public bool notEntitled;
        }

        public static async Task<Identity> SignInAsync(Action<string> progress)
        {
            var cfg = OnlineConfig.Get();
            if (!OnlineConfig.IsQuestDevice)
            {
                if (!cfg.devLoginOutsideQuest)
                    return new Identity { error = "Meta sign-in is only available on Quest" };
                // Stable per machine, so the same dev account comes back every time.
                var id = "dev-" + Hash(SystemInfo.deviceUniqueIdentifier);
                return new Identity { userId = id, nonce = "dev", displayName = "Dev " + id.Substring(4, 4) };
            }

            try
            {
                progress?.Invoke("Connecting to Meta...");
                var init = await Await(Oculus.Platform.Core.AsyncInitialize(string.IsNullOrEmpty(cfg.metaAppId) ? null : cfg.metaAppId));
                if (init.IsError) return new Identity { error = "Meta platform unavailable: " + init.GetError().Message };

                progress?.Invoke("Checking your copy of VinoAge...");
                var ent = await Await(Entitlements.IsUserEntitledToApplication());
                if (ent.IsError) return new Identity { notEntitled = true, error = "This copy of VinoAge is not linked to your Meta account." };

                progress?.Invoke("Signing in...");
                var user = await Await(Users.GetLoggedInUser());
                if (user.IsError || user.Data == null) return new Identity { error = "Could not read your Meta account" };

                var proof = await Await(Users.GetUserProof());
                if (proof.IsError || proof.Data == null) return new Identity { error = "Could not get a Meta sign-in proof" };

                var name = !string.IsNullOrEmpty(user.Data.DisplayName) ? user.Data.DisplayName : user.Data.OculusID;
                return new Identity { userId = user.Data.ID.ToString(), nonce = proof.Data.Value, displayName = name };
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                return new Identity { error = "Meta sign-in failed" };
            }
        }

        static Task<Message<T>> Await<T>(Request<T> request)
        {
            var tcs = new TaskCompletionSource<Message<T>>();
            request.OnComplete(m => tcs.TrySetResult(m));
            return tcs.Task;
        }

        static Task<Message> Await(Request request)
        {
            var tcs = new TaskCompletionSource<Message>();
            request.OnComplete(m => tcs.TrySetResult(m));
            return tcs.Task;
        }

        static string Hash(string s)
        {
            using var sha = System.Security.Cryptography.SHA256.Create();
            var b = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(s ?? "unknown"));
            return BitConverter.ToString(b, 0, 8).Replace("-", "").ToLowerInvariant();
        }
    }
}
