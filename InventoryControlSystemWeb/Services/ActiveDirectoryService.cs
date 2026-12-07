
using System.DirectoryServices.Protocols;
using System.Net;
using System.Text;

namespace InventoryControlSystemWeb.Services
{
    public class ActiveDirectoryService
    {
        private readonly IConfiguration _configuration;

        public ActiveDirectoryService(IConfiguration configuration)
        {
            _configuration = configuration;
        }

        public AdUserInfo AuthenticateAndGetGroups(
            string username,
            string password)
        {
            string server = _configuration["ActiveDirectory:Server"]!;
            int port = int.Parse(
                _configuration["ActiveDirectory:Port"] ?? "636");

            string baseDn = _configuration["ActiveDirectory:BaseDn"]!;

            username = username.Trim();

            string accountName = username.Contains("\\")
                ? username.Split('\\').Last()
                : username;

            string samAccountName = accountName.Split('@')[0];

            string domain = _configuration["ActiveDirectory:Domain"]!;

            string upn = accountName.Contains("@")
                            ? accountName
                            : $"{accountName}@{domain}";

            var identifier = new LdapDirectoryIdentifier(server, port);

            using var connection = new LdapConnection(identifier)
            {
                AuthType = AuthType.Basic,
                Credential = new NetworkCredential(upn, password),
                Timeout = TimeSpan.FromSeconds(10)
            };

            connection.SessionOptions.ProtocolVersion = 3;
            connection.SessionOptions.SecureSocketLayer = true;

            // Authenticate against Active Directory
            connection.Bind();

            // Find the authenticated user
            string filter =
                $"(&(objectCategory=person)(objectClass=user)" +
                $"(sAMAccountName={EscapeLdapFilter(samAccountName)}))";

            var request = new SearchRequest(
                baseDn,
                filter,
                SearchScope.Subtree,
                "sAMAccountName",
                "displayName",
                "userPrincipalName",
                "memberOf"
            );

            var response =
                (SearchResponse)connection.SendRequest(request);

            if (response.Entries.Count == 0)
                throw new InvalidOperationException(
                    "Authenticated AD user was not found.");

            var entry = response.Entries[0];

            var groups = new List<string>();

            if (entry.Attributes["memberOf"] != null)
            {
                foreach (var value in
                    entry.Attributes["memberOf"].GetValues(typeof(string)))
                {
                    groups.Add(value.ToString()!);
                }
            }

            return new AdUserInfo
            {
                UserName = entry.Attributes["sAMAccountName"][0].ToString()!,
                DisplayName = entry.Attributes["displayName"]?[0]?.ToString() ?? "",
                UserPrincipalName = entry.Attributes["userPrincipalName"]?[0]?.ToString() ?? "",
                Groups = groups
            };
        }

        private static string EscapeLdapFilter(string value)
        {
            var result = new StringBuilder();

            foreach (char c in value)
            {
                result.Append(c switch
                {
                    '\\' => "\\5c",
                    '*' => "\\2a",
                    '(' => "\\28",
                    ')' => "\\29",
                    '\0' => "\\00",
                    _ => c.ToString()
                });
            }

            return result.ToString();
        }
    }

    public class AdUserInfo
    {
        public string UserName { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string UserPrincipalName { get; set; } = "";
        public List<string> Groups { get; set; } = new();
    }
}
