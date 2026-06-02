using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace SocialMediaPoster.Services;

public class XPlatformService : ISocialMediaService
{
    public string PlatformName => "X (Twitter)";
    public bool IsConnected { get; private set; }

    private string _accessToken = string.Empty;
    private string _refreshToken = string.Empty;

    // Real API credentials (You obtain these from the X Developer Portal)
    private static readonly string ClientId = Environment.GetEnvironmentVariable("X_CLIENT_ID");
    private static readonly string ClientSecret = Environment.GetEnvironmentVariable("X_CLIENT_SECRET");
    private const string RedirectUri = "http://127.0.0.1:5001/";

    // Path to securely save encrypted tokens in Windows AppData
    private string SecureTokenPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "SocialMediaPoster",
        "x_tokens.bin"
    );

    public XPlatformService()
    {
        // Check for existing valid sessions on app startup
        LoadSecureTokens();
    }

    public async Task<bool> ConnectAsync()
    {
        // 1. Generate PKCE (Proof Key for Code Exchange) to protect the authorization code
        string codeVerifier = GenerateCodeVerifier();
        string codeChallenge = GenerateCodeChallenge(codeVerifier);
        string state = Guid.NewGuid().ToString("N");

        // 2. Setup local HTTP Loopback Listener to intercept the redirect callback
        using HttpListener listener = new();
        listener.Prefixes.Add(RedirectUri);
        try
        {
            listener.Start();
        }
        catch (HttpListenerException)
        {
            // Port might be in use or requires higher privileges
            return false;
        }

        // 3. Construct the official X OAuth 2.0 Auth URL
        string authUrl = "https://x.com/i/oauth2/authorize" +
                         "?response_type=code" +
                         $"&client_id={ClientId}" +
                         $"&redirect_uri={Uri.EscapeDataString(RedirectUri)}" +
                         "&scope=tweet.read%20tweet.write%20users.read%20offline.access" + // offline.access gives us a Refresh Token
                         $"&state={state}" +
                         $"&code_challenge={codeChallenge}" +
                         "&code_challenge_method=S256";

        try
        {
            // 4. Launch the default system web browser
            Process.Start(new ProcessStartInfo
            {
                FileName = authUrl,
                UseShellExecute = true
            });

            // 5. Block asynchronously until the user logs into the browser and redirects
            HttpListenerContext context = await listener.GetContextAsync();
            HttpListenerRequest request = context.Request;

            string? incomingCode = request.QueryString["code"];
            string? incomingState = request.QueryString["state"];

            // 6. Send a success message back to the browser tab UI
            HttpListenerResponse response = context.Response;
            string htmlResponse = "<html><body style='font-family:sans-serif;text-align:center;margin-top:50px;'>" +
                                  "<h2>Authentication Complete!</h2><p>You can safely close this browser window.</p>" +
                                  "</body></html>";
            byte[] buffer = Encoding.UTF8.GetBytes(htmlResponse);
            response.ContentLength64 = buffer.Length;
            await response.OutputStream.WriteAsync(buffer);
            response.OutputStream.Close();
            listener.Stop();

            // Validate state parameter to protect against CSRF attacks
            if (incomingState != state || string.IsNullOrEmpty(incomingCode))
            {
                return false;
            }

            // 7. Exchange Authorization Code for Access & Refresh Tokens
            return await ExchangeCodeForTokensAsync(incomingCode, codeVerifier);
        }
        catch
        {
            if (listener.IsListening) listener.Stop();
            return false;
        }
    }

    private async Task<bool> ExchangeCodeForTokensAsync(string code, string codeVerifier)
    {
        using HttpClient client = new();

        // OAuth 2.0 specs require Client Credentials via Basic Auth header
        string authHeader = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authHeader);

        FormUrlEncodedContent postData = new([
            new KeyValuePair<string, string>("code", code),
            new KeyValuePair<string, string>("grant_type", "authorization_code"),
            new KeyValuePair<string, string>("redirect_uri", RedirectUri),
            new KeyValuePair<string, string>("code_verifier", codeVerifier)
        ]);

        HttpResponseMessage response = await client.PostAsync("https://api.twitter.com/2/oauth2/token", postData);
        if (!response.IsSuccessStatusCode) return false;

        string jsonResult = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(jsonResult);
        JsonElement root = doc.RootElement;

        string? access = root.GetProperty("access_token").GetString();
        string? refresh = root.GetProperty("refresh_token").GetString();

        if (access is not null && refresh is not null)
        {
            SaveSecureTokens(access, refresh);
            return true;
        }

        return false;
    }

    public async Task<bool> PostMessageAsync(string message, string? mediaPath = null)
    {
        if (!IsConnected) return false;

        using HttpClient client = new();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);

        // Construct the JSON body payload required by X API v2
        var payload = new { text = message };
        string jsonPayload = JsonSerializer.Serialize(payload);
        using StringContent content = new(jsonPayload, Encoding.UTF8, "application/json");

        HttpResponseMessage response = await client.PostAsync("https://api.x.com/2/tweets", content);

        // If unauthorized, token might be expired. Try refreshing it once automatically.
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            bool refreshed = await RefreshAccessTokenAsync();
            if (refreshed)
            {
                // Re-try the original post with the new token
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _accessToken);
                response = await client.PostAsync("https://api.x.com/2/tweets", content);
            }
        }

        return response.IsSuccessStatusCode;
    }

    private async Task<bool> RefreshAccessTokenAsync()
    {
        if (string.IsNullOrEmpty(_refreshToken)) return false;

        using HttpClient client = new();
        string authHeader = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}"));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", authHeader);

        FormUrlEncodedContent postData = new([
            new KeyValuePair<string, string>("grant_type", "refresh_token"),
            new KeyValuePair<string, string>("refresh_token", _refreshToken),
            new KeyValuePair<string, string>("client_id", ClientId)
        ]);

        HttpResponseMessage response = await client.PostAsync("https://api.twitter.com/2/oauth2/token", postData);
        if (!response.IsSuccessStatusCode) return false;

        string jsonResult = await response.Content.ReadAsStringAsync();
        using JsonDocument doc = JsonDocument.Parse(jsonResult);
        JsonElement root = doc.RootElement;

        string? access = root.GetProperty("access_token").GetString();
        string? refresh = root.GetProperty("refresh_token").GetString();

        if (access is not null && refresh is not null)
        {
            SaveSecureTokens(access, refresh);
            return true;
        }

        return false;
    }

    // --- SECURE STORAGE OPERATIONS (DPAPI) ---

    private void SaveSecureTokens(string accessToken, string refreshToken)
    {
        _accessToken = accessToken;
        _refreshToken = refreshToken;
        IsConnected = true;

        string directory = Path.GetDirectoryName(SecureTokenPath)!;
        if (!Directory.Exists(directory)) Directory.CreateDirectory(directory);

        string rawTokenData = $"{_accessToken}||{_refreshToken}";
        byte[] plainBytes = Encoding.UTF8.GetBytes(rawTokenData);

        // Securely encrypt the tokens specifically to the logged-in Windows profile
        byte[] encryptedBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(SecureTokenPath, encryptedBytes);
    }

    private void LoadSecureTokens()
    {
        if (!File.Exists(SecureTokenPath)) return;

        try
        {
            byte[] encryptedBytes = File.ReadAllBytes(SecureTokenPath);
            byte[] plainBytes = ProtectedData.Unprotect(encryptedBytes, null, DataProtectionScope.CurrentUser);
            string rawTokenData = Encoding.UTF8.GetString(plainBytes);

            string[] parts = rawTokenData.Split("||");
            if (parts.Length == 2)
            {
                _accessToken = parts[0];
                _refreshToken = parts[1];
                IsConnected = true;
            }
        }
        catch
        {
            IsConnected = false;
        }
    }

    // --- PKCE CRYPTOGRAPHY HELPERS ---

    private static string GenerateCodeVerifier()
    {
        byte[] randomBytes = new byte[32];
        using RandomNumberGenerator rng = RandomNumberGenerator.Create();
        rng.GetBytes(randomBytes);
        return Convert.ToBase64String(randomBytes)
            .Replace("+", "-").Replace("/", "_").Replace("=", "").Trim();
    }

    private static string GenerateCodeChallenge(string codeVerifier)
    {
        byte[] challengeBytes = SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier));
        return Convert.ToBase64String(challengeBytes)
            .Replace("+", "-").Replace("/", "_").Replace("=", "").Trim();
    }
}