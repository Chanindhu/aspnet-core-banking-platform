namespace BankBusinessApi.Services
{
    public sealed class DataApiOptions
    {
        public string BaseUrl { get; set; } = "";
        public string ApiKey { get; set; } = "";
        /// <summary>Header name used by the Data tier to validate internal calls (default: X-Internal-Api-Key).</summary>
        public string Header { get; set; } = "X-Internal-Api-Key";
    }
}
