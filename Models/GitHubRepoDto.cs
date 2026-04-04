namespace GitHubConnector.Models
{
    public class GitHubRepoDto
    {
        public string Name { get; set; } = string.Empty;
        public string Full_Name { get; set; } = string.Empty;
        public bool Private { get; set; }
        public string Html_Url { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
    }
}