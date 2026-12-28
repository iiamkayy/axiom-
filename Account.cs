using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AxiomOptimizer;

public record Session(string Username, string Email, string Token);
record LocalUser(string Username, string Email, string Salt, string Hash);

public static class Account
{
    // Put your website's API address here, for example "https://yoursite.com/api/app".
    // While it is empty, accounts are stored only on this PC. See ACCOUNT-API.md.
    public const string ApiUrl = "";
    public static bool Online => ApiUrl != "";
    public static Session? Current { get; private set; }

    static readonly string SessionFile = Path.Combine(Prefs.Dir, "session.bin");
    static readonly string UsersFile = Path.Combine(Prefs.Dir, "accounts.json");
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public static async Task<bool> Restore()
    {
        try
        {
            var saved = JsonSerializer.Deserialize<Session>(ProtectedData.Unprotect(File.ReadAllBytes(SessionFile), null, DataProtectionScope.CurrentUser))!;
            // A session from before the website was connected does not count.
            if (Online == (saved.Token == "local")) return false;
            if (Online)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, ApiUrl + "/me");
                request.Headers.Authorization = new("Bearer", saved.Token);
                try { using var response = await Http.SendAsync(request); if ((int)response.StatusCode == 401) return false; }
                catch (HttpRequestException) { } // Offline: keep the saved sign-in.
                catch (TaskCanceledException) { }
            }
            Current = saved;
            return true;
        }
        catch { return false; }
    }

    // Returns null on success, otherwise a message for the user.
    public static async Task<string?> SignIn(bool create, string username, string email, string password)
    {
        email = email.Trim().ToLowerInvariant();
        username = username.Trim();
        if (!email.Contains('@')) return "Enter your email address.";
        if (password.Length < 8) return "Use a password of at least 8 characters.";
        if (create && username.Length < 3) return "Use a username of at least 3 characters.";
        try
        {
            if (Online)
            {
                if (!ApiUrl.StartsWith("https://")) return "The account server must use https.";
                using var response = await Http.PostAsJsonAsync(ApiUrl + (create ? "/register" : "/login"), new { username, email, password });
                if (!response.IsSuccessStatusCode) return (int)response.StatusCode switch { 401 => "Wrong email or password.", 409 => "That account already exists.", var c => $"The server returned error {c}." };
                Keep(await response.Content.ReadFromJsonAsync<Session>() ?? throw new InvalidDataException("Empty answer"));
                return null;
            }
            var users = File.Exists(UsersFile) ? JsonSerializer.Deserialize<List<LocalUser>>(File.ReadAllText(UsersFile))! : [];
            var user = users.FirstOrDefault(u => u.Email == email);
            if (create)
            {
                if (user != null) return "That account already exists.";
                var salt = RandomNumberGenerator.GetBytes(16);
                users.Add(user = new(username, email, Convert.ToBase64String(salt), Hash(password, salt)));
                Directory.CreateDirectory(Prefs.Dir);
                File.WriteAllText(UsersFile, JsonSerializer.Serialize(users));
            }
            else if (user == null || !CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(user.Hash), Encoding.ASCII.GetBytes(Hash(password, Convert.FromBase64String(user.Salt)))))
                return "Wrong email or password.";
            Keep(new(user.Username, user.Email, "local"));
            return null;
        }
        catch (Exception e) { return "Could not sign in: " + e.Message; }
    }

    static string Hash(string password, byte[] salt) => Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(password, salt, 600_000, HashAlgorithmName.SHA256, 32));

    static void Keep(Session session)
    {
        Current = session;
        Directory.CreateDirectory(Prefs.Dir);
        File.WriteAllBytes(SessionFile, ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(session), null, DataProtectionScope.CurrentUser));
    }

    public static string AvatarPath(string email) => Path.Combine(Prefs.Dir, "avatars", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(email)))[..24] + ".png");

    // Saves a small square copy of the chosen picture.
    public static void SetAvatar(string email, string file)
    {
        var source = new BitmapImage();
        using (var input = File.OpenRead(file))
        {
            source.BeginInit(); source.CacheOption = BitmapCacheOption.OnLoad; source.StreamSource = input; source.EndInit();
        }
        var side = Math.Min(source.PixelWidth, source.PixelHeight);
        var square = new CroppedBitmap(source, new Int32Rect((source.PixelWidth - side) / 2, (source.PixelHeight - side) / 2, side, side));
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(new TransformedBitmap(square, new ScaleTransform(128.0 / side, 128.0 / side))));
        Directory.CreateDirectory(Path.GetDirectoryName(AvatarPath(email))!);
        using var output = File.Create(AvatarPath(email));
        png.Save(output);
    }

    public static string? PickPicture()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp" };
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    public static void SignOut() { Current = null; Directory.CreateDirectory(Prefs.Dir); File.Delete(SessionFile); }
}
