using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace AMRTechHub.Services
{
    public record SocialProfile(string Email, bool? EmailVerified, string? FirstName, string? LastName);

    // Minimal server-side OAuth 2.0 authorization-code flow for Google and Apple.
    // Credentials come from configuration (env vars Google__ClientId, Google__ClientSecret,
    // Apple__ClientId, Apple__TeamId, Apple__KeyId, Apple__PrivateKey on the host).
    public class SocialAuthService
    {
        private readonly IHttpClientFactory _httpFactory;
        private readonly IConfiguration _config;

        public SocialAuthService(IHttpClientFactory httpFactory, IConfiguration config)
        {
            _httpFactory = httpFactory;
            _config = config;
        }

        private string GoogleClientId => (_config["Google:ClientId"] ?? string.Empty).Trim();
        private string GoogleClientSecret => (_config["Google:ClientSecret"] ?? string.Empty).Trim();
        private string AppleClientId => (_config["Apple:ClientId"] ?? string.Empty).Trim();
        private string AppleTeamId => (_config["Apple:TeamId"] ?? string.Empty).Trim();
        private string AppleKeyId => (_config["Apple:KeyId"] ?? string.Empty).Trim();
        private string ApplePrivateKey => (_config["Apple:PrivateKey"] ?? string.Empty).Replace("\\n", "\n").Trim();

        public bool IsConfigured(string provider) => provider switch
        {
            "Google" => GoogleClientId.Length > 0 && GoogleClientSecret.Length > 0,
            "Apple" => AppleClientId.Length > 0 && AppleTeamId.Length > 0 &&
                       AppleKeyId.Length > 0 && ApplePrivateKey.Length > 0,
            _ => false
        };

        public string BuildAuthorizeUrl(string provider, string redirectUri, string state)
        {
            if (provider == "Google")
            {
                return "https://accounts.google.com/o/oauth2/v2/auth" +
                       "?client_id=" + Uri.EscapeDataString(GoogleClientId) +
                       "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                       "&response_type=code" +
                       "&scope=" + Uri.EscapeDataString("openid email profile") +
                       "&state=" + Uri.EscapeDataString(state) +
                       "&prompt=select_account&access_type=online";
            }

            if (provider == "Apple")
            {
                return "https://appleid.apple.com/auth/authorize" +
                       "?client_id=" + Uri.EscapeDataString(AppleClientId) +
                       "&redirect_uri=" + Uri.EscapeDataString(redirectUri) +
                       "&response_type=code" +
                       "&scope=" + Uri.EscapeDataString("name email") +
                       "&response_mode=form_post" +
                       "&state=" + Uri.EscapeDataString(state);
            }

            throw new ArgumentException("Unknown provider", nameof(provider));
        }

        public async Task<(bool Success, string? Error, SocialProfile? Profile)> ExchangeCodeAsync(
            string provider, string code, string redirectUri, string? appleUserNameJson, CancellationToken ct)
        {
            try
            {
                return provider switch
                {
                    "Google" => await ExchangeGoogleAsync(code, redirectUri, ct),
                    "Apple" => await ExchangeAppleAsync(code, redirectUri, appleUserNameJson, ct),
                    _ => (false, "Unknown sign-in provider.", null)
                };
            }
            catch (Exception ex)
            {
                return (false, "Unable to reach " + provider + " sign-in. " + ex.Message, null);
            }
        }

        private async Task<(bool, string?, SocialProfile?)> ExchangeGoogleAsync(string code, string redirectUri, CancellationToken ct)
        {
            HttpClient http = _httpFactory.CreateClient();
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "https://oauth2.googleapis.com/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = GoogleClientId,
                    ["client_secret"] = GoogleClientSecret,
                    ["code"] = code,
                    ["grant_type"] = "authorization_code",
                    ["redirect_uri"] = redirectUri
                })
            };

            using HttpResponseMessage tokenResponse = await http.SendAsync(tokenRequest, ct);
            string tokenBody = await tokenResponse.Content.ReadAsStringAsync(ct);
            if (!tokenResponse.IsSuccessStatusCode)
                return (false, "Google rejected the sign-in code. Please try again.", null);

            using JsonDocument tokenDoc = JsonDocument.Parse(tokenBody);
            if (!tokenDoc.RootElement.TryGetProperty("access_token", out JsonElement accessToken))
                return (false, "Google did not return an access token.", null);

            using var userRequest = new HttpRequestMessage(HttpMethod.Get, "https://www.googleapis.com/oauth2/v3/userinfo");
            userRequest.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", accessToken.GetString());
            using HttpResponseMessage userResponse = await http.SendAsync(userRequest, ct);
            string userBody = await userResponse.Content.ReadAsStringAsync(ct);
            if (!userResponse.IsSuccessStatusCode)
                return (false, "Google did not return your profile details.", null);

            using JsonDocument userDoc = JsonDocument.Parse(userBody);
            JsonElement root = userDoc.RootElement;
            string? email = root.TryGetProperty("email", out JsonElement emailEl) ? emailEl.GetString() : null;
            bool? verified = root.TryGetProperty("email_verified", out JsonElement verifiedEl)
                ? verifiedEl.ValueKind == JsonValueKind.True
                : null;
            string? firstName = root.TryGetProperty("given_name", out JsonElement givenEl) ? givenEl.GetString() : null;
            string? lastName = root.TryGetProperty("family_name", out JsonElement familyEl) ? familyEl.GetString() : null;

            if (string.IsNullOrWhiteSpace(email))
                return (false, "Google did not share an email address with this app.", null);
            if (verified == false)
                return (false, "Your Google email address is not verified yet.", null);

            return (true, null, new SocialProfile(email.Trim(), verified, firstName, lastName));
        }

        private async Task<(bool, string?, SocialProfile?)> ExchangeAppleAsync(string code, string redirectUri, string? appleUserNameJson, CancellationToken ct)
        {
            string clientSecret = BuildAppleClientSecret();
            HttpClient http = _httpFactory.CreateClient();
            using var tokenRequest = new HttpRequestMessage(HttpMethod.Post, "https://appleid.apple.com/auth/token")
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    ["client_id"] = AppleClientId,
                    ["client_secret"] = clientSecret,
                    ["code"] = code,
                    ["grant_type"] = "authorization_code",
                    ["redirect_uri"] = redirectUri
                })
            };

            using HttpResponseMessage tokenResponse = await http.SendAsync(tokenRequest, ct);
            string tokenBody = await tokenResponse.Content.ReadAsStringAsync(ct);
            if (!tokenResponse.IsSuccessStatusCode)
                return (false, "Apple rejected the sign-in code. Please try again.", null);

            using JsonDocument tokenDoc = JsonDocument.Parse(tokenBody);
            if (!tokenDoc.RootElement.TryGetProperty("id_token", out JsonElement idTokenEl))
                return (false, "Apple did not return an identity token.", null);

            JsonElement? payload = DecodeJwtPayload(idTokenEl.GetString());
            if (payload == null || !payload.Value.TryGetProperty("email", out JsonElement emailEl))
                return (false, "Apple did not share an email address with this app.", null);

            bool? verified = null;
            if (payload.Value.TryGetProperty("email_verified", out JsonElement verifiedEl))
            {
                verified = verifiedEl.ValueKind == JsonValueKind.True ||
                           (verifiedEl.ValueKind == JsonValueKind.String &&
                            string.Equals(verifiedEl.GetString(), "true", StringComparison.OrdinalIgnoreCase));
            }

            string? firstName = null, lastName = null;
            if (!string.IsNullOrWhiteSpace(appleUserNameJson))
            {
                try
                {
                    using JsonDocument userDoc = JsonDocument.Parse(appleUserNameJson);
                    if (userDoc.RootElement.TryGetProperty("name", out JsonElement nameEl))
                    {
                        firstName = nameEl.TryGetProperty("firstName", out JsonElement f) ? f.GetString() : null;
                        lastName = nameEl.TryGetProperty("lastName", out JsonElement l) ? l.GetString() : null;
                    }
                }
                catch (JsonException) { /* name is optional; fall back to placeholders */ }
            }

            return (true, null, new SocialProfile(emailEl.GetString()!.Trim(), verified, firstName, lastName));
        }

        // Apple requires the OAuth client_secret to be an ES256-signed JWT built from the
        // developer's .p8 key (Team ID + Key ID + Services ID).
        private string BuildAppleClientSecret()
        {
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string header = Base64Url(Encoding.UTF8.GetBytes(
                JsonSerializer.Serialize(new { alg = "ES256", kid = AppleKeyId })));
            string claims = Base64Url(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new
            {
                iss = AppleTeamId,
                iat = now,
                exp = now + 86400 * 150,
                aud = "https://appleid.apple.com",
                sub = AppleClientId
            })));

            string signingInput = header + "." + claims;
            using ECDsa ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(ApplePrivateKey);
            byte[] signature = ecdsa.SignData(Encoding.ASCII.GetBytes(signingInput), HashAlgorithmName.SHA256);
            return signingInput + "." + Base64Url(signature);
        }

        private static JsonElement? DecodeJwtPayload(string? jwt)
        {
            if (string.IsNullOrWhiteSpace(jwt)) return null;
            string[] parts = jwt.Split('.');
            if (parts.Length < 2) return null;

            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            switch (payload.Length % 4)
            {
                case 2: payload += "=="; break;
                case 3: payload += "="; break;
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(Convert.FromBase64String(payload));
                return doc.RootElement.Clone();
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Base64Url(byte[] bytes) =>
            Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    }
}
