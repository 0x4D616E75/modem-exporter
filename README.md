# Modem Exporter

Native-AOT-capable .NET Prometheus exporter for an Arris TG3442S cable modem.

The modem has no dedicated monitoring API, so the exporter logs in to the Web UI, calls only documented read-only endpoints, parses the status pages, and exposes Prometheus text at `/metrics`.

## Configuration

CLI arguments override environment variables.

| CLI | Environment | Default |
| --- | --- | --- |
| `--modem-url` | `MODEM_EXPORTER_MODEM_URL` | `http://192.168.0.1` |
| `--username` | `MODEM_EXPORTER_USERNAME` | `admin` |
| `--password` | `MODEM_EXPORTER_PASSWORD` | required |
| `--listen-url` | `MODEM_EXPORTER_LISTEN_URL` | `http://0.0.0.0:9467` |
| `--scrape-timeout-seconds` | `MODEM_EXPORTER_SCRAPE_TIMEOUT_SECONDS` | `10` |
| `--allow-session-takeover` | `MODEM_EXPORTER_ALLOW_SESSION_TAKEOVER` | `false` |

Example:

```bash
MODEM_EXPORTER_PASSWORD='<password>' dotnet run --project src/ModemExporter -- --modem-url http://192.168.0.1 --username admin
```

Then scrape:

```bash
curl http://localhost:9467/metrics
```

If the modem reports an existing Web UI session, the exporter fails the scrape by default. Set `--allow-session-takeover true` only if the exporter is allowed to take over that Web UI session.

## Native AOT

Publish a local native binary:

```bash
dotnet publish src/ModemExporter/ModemExporter.csproj -c Release -o publish/modem-exporter
```

## Metrics

The exporter emits:

- scrape status and duration
- Internet, Ethernet, Wi-Fi, battery, and firewall state
- hardware/software info without serial number, MAC addresses, or IP addresses
- system uptime
- DOCSIS downstream/upstream frequency, power, SNR/RxMER, symbol rate, and lock status
- DOCSIS codeword counters

Endpoint discovery notes are documented in [`docs/arris-tg3442s-endpoints.md`](docs/arris-tg3442s-endpoints.md). Sanitized endpoint fixtures are in [`mocks/arris-tg3442s`](mocks/arris-tg3442s).

## Verification

```bash
dotnet test
dotnet publish src/ModemExporter/ModemExporter.csproj -c Release -o publish/modem-exporter
```

## Container images

GitHub Actions builds Linux and FreeBSD OCI images for amd64. Pull requests and
branch pushes build both images; pushes to the default branch and `v*` tags also
publish them to GitHub Container Registry as `ghcr.io/<owner>/<repository>`.
Image names are lowercase. The default branch publishes `linux-latest` and
`freebsd-latest`; version tags publish `linux-v<version>` and
`freebsd-v<version>`. Published builds also receive `linux-<commit-sha>` or
`freebsd-<commit-sha>` tags. Package visibility is managed in GitHub Packages.

The FreeBSD job uses a FreeBSD 15.2 virtual machine and native Podman; no
self-hosted runner is required. FreeBSD container support is experimental.

## Maintenance

Dependabot checks GitHub Actions, NuGet packages, Docker base images and the
release tools for updates weekly and opens pull requests. The same .NET tests
and platform builds run on pull requests and pushes; image publication and
releases are restricted to the default branch and version tags. Review and
merge dependency updates after the checks pass.

## License

This project is available under the [MIT License](LICENSE).

## Binary releases and versioning

Each CI run builds native amd64 executables for Linux, FreeBSD 15 and Windows
and provides them as workflow artifacts. On the default branch, after all builds
succeed, semantic-release analyzes Conventional Commits and publishes a GitHub
Release with the three binaries and matching `linux-v<version>` and
`freebsd-v<version>` image tags. Downloaded Unix binaries may need
`chmod +x` before running.

The first release is `v1.0.0` if no SemVer tag exists. Subsequent `fix:`
commits create patch releases, `feat:` commits create minor releases, and
breaking changes (`!` or a `BREAKING CHANGE:` footer) create major releases.
Other commits do not by themselves trigger a release. The repository's Actions
workflow token needs permission to write contents and packages.
