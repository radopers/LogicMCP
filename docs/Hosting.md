# Hosting LogicMCP

For one PC, keep the defaults. For a few remote AI clients, start with a **key-protected pilot**. Each client needs support for MCP Streamable HTTP and a configurable bearer token or Authorization header. The server does not provide OAuth sign-in, anonymous access or a signup page.

| Mode | Where it listens | What the client uses |
|---|---|---|
| Local `--http` | 127.0.0.1 on port 52742 by default | `http://127.0.0.1:52742/mcp` |
| HTTPS through Caddy | LogicMCP on loopback, Caddy on public ports 80 and 443 | `https://mcp.example.org/mcp` and a key |
| Direct HTTPS | The selected IP and the port in the public URL | The HTTPS URL plus `/mcp` and a key |

`0.0.0.0` means every IPv4 interface on the machine. Clients connect using a real hostname. **Never forward the unauthenticated local mode.** In proxy mode, keep the proxy and LogicMCP on the same host. Preserve the original Host header. If a client sends Origin, it must equal the configured HTTPS origin. Browser access from unrelated sites is intentionally blocked.

## Build the Linux server

On Windows with the .NET SDK and PowerShell 7, from the source folder run

```powershell
.\Publish-Linux.ps1
```

The output is `Portable/Release/LogicMCP-Server-linux-x64.tar.gz`. Keep the displayed SHA-256 checksum. The archive includes .NET and ASP.NET Core. Use an **x86-64** Linux VM with glibc, not ARM or Alpine. The Windows workbench stays on your PC. Rebuild the archive for .NET security updates. Keep the publish directory free of credentials and personal files.

## Ubuntu on Vultr

These steps assume a **fresh, dedicated Ubuntu 24.04 LTS x64 instance**. They install a system service and replace the stock Caddy configuration. If the machine already serves other sites, merge the site block manually. Review the provider's current charges before deploying.

1. In Vultr Cloud Compute, choose an x64 instance with public IPv4 and SSH key access. A starting estimate is 2 vCPUs and 4 GB RAM for two concurrent jobs. Measure your workload before committing to a larger plan.
2. [Create a firewall group](https://docs.vultr.com/products/network/firewall-groups/provisioning) and [attach it](https://docs.vultr.com/products/network/firewall-groups/management/link). Allow TCP 22 from your administration IP, TCP 80 and 443 from the internet. Keep 52742 closed. Apply equivalent rules for IPv6 if enabled. Confirm SSH still works in a second terminal before closing the first.
3. Point a DNS A record for a name you control at the VM's IPv4 address. Only publish an AAAA record if IPv6 also works. Replace `mcp.example.org` below with that name. Check with `Resolve-DnsName` from Windows.
4. Use the SSH account provided by the VM with root or sudo access. Verify the server host key using the provider console before accepting it. In PowerShell from the project folder, replace the example IP and account.

```powershell
$vm = 'root@192.0.2.10'
scp .\Portable\Release\LogicMCP-Server-linux-x64.tar.gz .\deploy\logicmcp.service .\deploy\Caddyfile "${vm}:"
ssh $vm
```

Run the remaining shell blocks **on Ubuntu**, in the directory containing the three uploads. Confirm the checksum matches the Windows build before installing. Update Ubuntu and reboot first if required.

```bash
sha256sum LogicMCP-Server-linux-x64.tar.gz
sudo apt update
sudo apt upgrade
sudo apt install caddy openssl curl ca-certificates libicu74 libssl3t64 zlib1g
```

If Caddy is unavailable from your Ubuntu sources, use its [official Ubuntu installation steps](https://caddyserver.com/docs/install#debian-ubuntu-raspbian). [Caddy manages the TLS certificate](https://caddyserver.com/docs/automatic-https/) and renews it while DNS and ports remain reachable.

### Install the release and issue the first key

```bash
domain=mcp.example.org
release=/opt/logicmcp/0.3.0
sudo install -d -m 755 "$release"
sudo tar --no-same-owner --no-same-permissions -xzf LogicMCP-Server-linux-x64.tar.gz -C "$release"
sudo chmod -R go-w "$release"
sudo chmod 755 "$release/LogicMCP.Server"
sudo ln -sfn "$release" /opt/logicmcp/current
sudo install -d -m 700 /etc/logicmcp
sudo sh -c 'umask 077 && openssl rand -hex 32 >> /etc/logicmcp/clients.keys'
```

Use the actual DNS name for `domain`. In a private SSH terminal, `sudo tail -n 1 /etc/logicmcp/clients.keys` displays the new key. Store it in your password manager. Send it only through a secure channel. Keep keys out of prompts, screenshots, Git, URLs and shell history. The [systemd service](../deploy/logicmcp.service) runs as a temporary unprivileged account and reads a protected copy of the key file.

### Configure and start

```bash
sed "s/mcp.example.org/$domain/g" logicmcp.service | sudo tee /etc/systemd/system/logicmcp.service >/dev/null
sudo systemctl daemon-reload
sudo systemctl enable --now logicmcp
sudo systemctl status logicmcp --no-pager
sudo cp -n /etc/caddy/Caddyfile /etc/caddy/Caddyfile.before-logicmcp
sed "s/mcp.example.org/$domain/g" Caddyfile | sudo tee /etc/caddy/Caddyfile >/dev/null
sudo caddy validate --config /etc/caddy/Caddyfile
sudo systemctl enable --now caddy
sudo systemctl reload caddy
sudo ss -ltnp | grep 52742
```

Expect only `127.0.0.1:52742`. If either service fails, inspect `sudo journalctl -u logicmcp -u caddy -n 60 --no-pager`. A 502 usually means Caddy cannot reach LogicMCP. A 403 suggests a host or origin mismatch. Check DNS and the firewall if certificate issuance fails.

### Test HTTPS

The first command should return **401**. The second should list six tools. It reads the key through stdin and verifies the public certificate. Never disable certificate verification.

```bash
curl -sS -o /dev/null -w '%{http_code}\n' "https://$domain/mcp"
sudo head -n 1 /etc/logicmcp/clients.keys | sed 's/^/Authorization: Bearer /' |
  curl -fsS -H @- -H 'Content-Type: application/json' \
    -H 'Accept: application/json, text/event-stream' \
    -H 'MCP-Protocol-Version: 2025-11-25' \
    -d '{"jsonrpc":"2.0","id":1,"method":"tools/list","params":{}}' "https://$domain/mcp"
```

Finally test from another network with an MCP client. Select Streamable HTTP, set the HTTPS URL ending in `/mcp` and configure `Authorization: Bearer YOUR_KEY`. If the client has a dedicated bearer token field, enter only the key. Ask the model to call `logic_help` and solve the five-mark ruler. Expect four solutions. An ordinary browser visit does not perform the MCP handshake.

### Operate and update

- Give each client a separate key. Repeat the `openssl` append command above for another key. Remove revoked lines with `sudoedit /etc/logicmcp/clients.keys`. Run `sudo systemctl restart logicmcp` after changes. Existing IDs and cursors expire on restart.
- Two workers process jobs concurrently. The remote listener allows eight requests in flight and 60 requests per minute per key. Back off on HTTP 429. Each request body is limited to 4 MiB. Remote jobs get at most 30 seconds and 256 MiB of cooperative allocation budget each. The two in-memory caches are shared in capacity. Each key can use only its own handles. These limits do not guarantee equal CPU time or process isolation.
- Watch `systemctl status logicmcp` and memory use under actual load. The unit caps the process at 1536 MiB. An overrun can restart the process and lose in-memory work. Do not accept arbitrary anonymous workloads. Review abuse controls and isolation before expanding beyond trusted users. Avoid confidential inputs on third-party machines.
- For an update, extract to a **new version directory**, apply the permissions and switch the `current` symlink as above. Restart the service and repeat the checks. To roll back, switch the symlink to the prior release and restart. To stop external access, run `sudo systemctl stop logicmcp`. Review provider billing separately.

## Windows or direct HTTPS

Both `LogicMCP.Server.exe` and `LogicMCP.WinForms.exe` accept the same listener arguments. Starting WinForms normally retains local HTTP. Its button shows the configured URL and stops or restarts the listener. Restart the application to reload keys. Generate a fresh file outside the repository, for example with PowerShell 7.4+ under your own user profile.

```powershell
$keys = Join-Path $HOME 'logicmcp.keys'
[Convert]::ToHexString([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) |
    Add-Content -LiteralPath $keys -Encoding ascii
```

Restrict access to the file. To use a same-machine HTTPS proxy configured like the [Caddy example](../deploy/Caddyfile), from the EXE folder run

```powershell
.\LogicMCP.Server.exe --http --public-url https://mcp.example.org --keys $keys
```

For a direct listener use a trusted PFX containing the private key and a certificate valid for the client's hostname. Supply its password through the process environment if required. An explicit LAN address can replace `0.0.0.0` to narrow exposure. Limit inbound firewall access to intended clients. This example uses a separate Windows machine name.

```powershell
$env:LOGICMCP_PFX_PASSWORD = Read-Host 'PFX password' -MaskInput
try {
    .\LogicMCP.WinForms.exe --http --public-url https://workbench.example.org:52742 --keys $keys --listen 0.0.0.0 --pfx C:\Private\workbench.pfx
} finally {
    Remove-Item Env:\LOGICMCP_PFX_PASSWORD
}
```

Use the same flags with the headless EXE if preferred. Direct TLS uses the public URL's port. `--port` selects the loopback port only in local or proxy mode. The server rejects a non-loopback binding without TLS, a public URL without keys and malformed key files. Renew direct certificates and restart the app before expiry.
