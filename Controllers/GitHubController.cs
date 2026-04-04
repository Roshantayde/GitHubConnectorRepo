using GitHubConnector.Services;
using Microsoft.AspNetCore.Mvc;

[ApiController]
[Route("api/github")]
public class GitHubController : ControllerBase
{
    private readonly IGitHubService _service;

    public GitHubController(IGitHubService service)
    {
        _service = service;
    }

    //  STEP 1: Get Device Code
    [HttpGet("device-code")]
    public async Task<IActionResult> GetDeviceCode()
    {
        var result = await _service.GetDeviceCode();

        return Ok(new
        {
            result.user_code,
            result.verification_uri,
            result.device_code
        });
    }

    // STEP 2: Get Token
    [HttpGet("token")]
    public async Task<IActionResult> GetToken([FromQuery] string deviceCode)
    {
        var token = await _service.PollForToken(deviceCode);
        return Ok(new { access_token = token });
    }

    // 🔹 STEP 3: Get Repos
    [HttpGet("repos")]
    public async Task<IActionResult> GetRepos([FromHeader(Name = "Authorization")] string authorization)
    {
        if (string.IsNullOrEmpty(authorization) || !authorization.StartsWith("Bearer "))
            return BadRequest("Use Bearer token");

        var token = authorization.Replace("Bearer ", "").Trim();

        var repos = await _service.GetRepositories(token);
        return Ok(repos);
    }
}