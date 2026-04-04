using GitHubConnector.Models;
using GitHubConnector.Services;
using Microsoft.Extensions.Caching.Memory;
using System.Net.Http.Headers;
using System.Text.Json;

public class GitHubService : IGitHubService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _config;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GitHubService> _logger;

    public GitHubService(HttpClient httpClient,
        IConfiguration config,
        IMemoryCache cache,
        ILogger<GitHubService> logger)
    {
        _httpClient = httpClient;
        _config = config;
        _cache = cache;
        _logger = logger;
    }

    // 🔹 STEP 1: Get Device Code
    public async Task<DeviceCodeResponse> GetDeviceCode()
    {
        var clientId = _config["GitHub:ClientId"];

        var request = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/device/code");

        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            { "client_id", clientId },
            { "scope", "repo" }
        });

        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        var response = await _httpClient.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        return JsonSerializer.Deserialize<DeviceCodeResponse>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }

    // STEP 2: Poll for Token
    public async Task<string> PollForToken(string deviceCode, CancellationToken cancellationToken = default)
    {
        var clientId = _config["GitHub:ClientId"];
        var startTime = DateTime.UtcNow;
        var timeout = TimeSpan.FromMinutes(1);

        while (!cancellationToken.IsCancellationRequested)
        {
            // Timeout check
            if (DateTime.UtcNow - startTime > timeout)
            {
                _logger.LogWarning("OAuth polling timed out");
                throw new TimeoutException("User did not authorize in time");
            }

            await Task.Delay(5000, cancellationToken);

            // 🔹 Create request
            var request = new HttpRequestMessage(HttpMethod.Post,"https://github.com/login/oauth/access_token");

            request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                { "client_id", clientId },
                { "device_code", deviceCode },
                { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" }
            });

            request.Headers.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));

            // Send request
            var response = await _httpClient.SendAsync(request, cancellationToken);
            var json = await response.Content.ReadAsStringAsync(cancellationToken);

            // HTTP error handling
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError("GitHub OAuth failed: {Status} {Response}", response.StatusCode, json);

                throw new HttpRequestException("GitHub OAuth request failed");
            }

            var result = JsonSerializer.Deserialize<JsonElement>(json);

            // Success case
            if (result.TryGetProperty("access_token", out var token))
            {
                _logger.LogInformation("Access token received successfully");
                return token.GetString()!;
            }

            // Error handling
            if (result.TryGetProperty("error", out var error))
            {
                var err = error.GetString();

                switch (err)
                {
                    case "authorization_pending":
                        _logger.LogInformation("Waiting for user authorization...");
                        continue;

                    case "slow_down":
                        _logger.LogWarning("GitHub asked to slow down polling");
                        await Task.Delay(5000, cancellationToken);
                        continue;

                    case "expired_token":
                        throw new Exception("Device code expired");

                    default:
                        throw new Exception($"OAuth Error: {err}");
                }
            }
        }

        throw new OperationCanceledException("Polling was cancelled");
    }
    // STEP 3: Get Repositories (with caching)
    public async Task<List<GitHubRepoDto>> GetRepositories(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new ArgumentException("Token cannot be null or empty.", nameof(token));

        var cacheKey = $"repos_{token}";

        if (_cache.TryGetValue(cacheKey, out List<GitHubRepoDto> cached))
            return cached;

        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/user/repos");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("GitHubConnector", "1.0"));

        var response = await _httpClient.SendAsync(request);

        var json = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            throw new UnauthorizedAccessException("Invalid token");

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("GitHub API failed with status {Status}: {Response}", response.StatusCode, json);
            throw new Exception("GitHub API request failed");
        }

        var repos = JsonSerializer.Deserialize<List<GitHubRepoDto>>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new List<GitHubRepoDto>();

        // Cache results for 5 minutes
        _cache.Set(cacheKey, repos, TimeSpan.FromMinutes(5));

        return repos;
    }
}