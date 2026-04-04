using GitHubConnector.Models;

namespace GitHubConnector.Services
{
    public interface IGitHubService
    {
        Task<DeviceCodeResponse> GetDeviceCode();
        Task<string> PollForToken(string deviceCode ,CancellationToken cancellation = default);
        Task<List<GitHubRepoDto>> GetRepositories(string token);
    }
}
