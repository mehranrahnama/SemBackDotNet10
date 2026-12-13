using System.Net.Sockets;
using SemBackDotNet10.SecurityDomain.Model.Entity;

namespace SemBackDotNet10.SecurityDomain.Infrastructure.Health;

public sealed class TcpLdapAuthenticator : ILdapAuthenticator
{
    public async Task CheckConnectionAsync(AuthProviderEntity provider, CancellationToken cancellationToken = default)
    {
        Exception? lastFailure = null;
        foreach (var address in (provider.LdapUrl ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Uri.TryCreate(address, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host) ||
                !(uri.Scheme.Equals("ldap", StringComparison.OrdinalIgnoreCase) || uri.Scheme.Equals("ldaps", StringComparison.OrdinalIgnoreCase)))
                continue;

            var port = uri.Port > 0 ? uri.Port : uri.Scheme.Equals("ldaps", StringComparison.OrdinalIgnoreCase) ? 636 : 389;
            try
            {
                using var client = new TcpClient();
                await client.ConnectAsync(uri.Host, port, cancellationToken);
                return;
            }
            catch (SocketException exception)
            {
                lastFailure = exception;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidOperationException("No configured LDAP server is reachable.", lastFailure);
    }
}
