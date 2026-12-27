# Security

Use local HTTP only on a trusted PC. Use an HTTPS origin and a separate bearer token per client for [remote access](docs/Hosting.md). Restrict the key file to the service administrator. Keep authorization headers, private networks, cursors, dumps and PFX files out of issue reports and logs.

LogicMCP evaluates submitted Boolean programs. Limits are cooperative and a job may still exhaust resources. Use a dedicated service account, OS resource controls and a firewall. Never turn the trusted local listener into a public endpoint.

If a key leaks, remove it, restart the application and issue a new key. Restarting discards in-memory networks and cursors. For a suspected security problem, use GitHub private vulnerability reporting if enabled. Otherwise request a private contact through a public issue without including sensitive details.
