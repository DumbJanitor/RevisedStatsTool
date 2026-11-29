using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.IO;
using System.Text.Json;

namespace StatsTool.Data
{
    public static class SessionService
    {
        private static readonly string SessionFilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "SalesScope",
            "session.json");

        private sealed class SessionData
        {
            public bool RememberMe { get; set; }
            public string SavedLogin { get; set; } = "";
        }

        public static void SaveRememberedLogin(bool rememberMe, string login)
        {
            if (!rememberMe || string.IsNullOrWhiteSpace(login))
            {
                ClearRememberedLogin();
                return;
            }

            string? directory = Path.GetDirectoryName(SessionFilePath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            var data = new SessionData
            {
                RememberMe = true,
                SavedLogin = login.Trim()
            };

            File.WriteAllText(SessionFilePath, JsonSerializer.Serialize(data));
        }

        public static string? LoadRememberedLogin()
        {
            try
            {
                if (!File.Exists(SessionFilePath))
                    return null;

                var data = JsonSerializer.Deserialize<SessionData>(
                    File.ReadAllText(SessionFilePath));

                return data is { RememberMe: true } && !string.IsNullOrWhiteSpace(data.SavedLogin)
                    ? data.SavedLogin
                    : null;
            }
            catch
            {
                return null;
            }
        }

        public static void ClearRememberedLogin()
        {
            try
            {
                if (File.Exists(SessionFilePath))
                    File.Delete(SessionFilePath);
            }
            catch
            {
                // Ignore file lock issues on cleanup
            }
        }
    }
}
