# Working on DownloadServerCLI

This is the program that starts one download server for charging stations: firmware
images and other files by HTTP GET and over SFTP, with a web interface, a JSON API and a
prompt. The program itself is small. The download server is in `libs/DownloadServer`, and
what it shares with its sibling programs is in `libs/WWCP_Node`; both are git submodules.
Use English for code, comments, documentation and commit messages.

## Start here

- Check `git status` and `git diff` before editing, here and in the submodule you are
  about to change. Keep changes you did not make.
- Get the submodules: `git submodule update --init --recursive`. On Windows, set
  `git config --global core.longpaths true` first.
- [README.md](README.md) says what the server does and how it is configured,
  [docs/Running-under-systemd.md](docs/Running-under-systemd.md) how it is installed.

## Find the right repository

| Area | Where |
| --- | --- |
| The download server's own switches, `--help`, what the banner says | `DownloadServerCLI/Program.cs` |
| Tests of the switches, the systemd units and the start | `DownloadServerCLITests/` |
| Settings, areas and files, download port, SFTP, record of downloads, downloaders, JSON API, prompt commands | `libs/DownloadServer/DownloadServer/` |
| The web interface (TypeScript, SCSS, webpack) | `libs/DownloadServer/DownloadServer/Frontend/` |
| What every kind of node has: accounts, certificates, SSH, logging, common switches, systemd units | `libs/WWCP_Node/WWCP_Node/` |
| Web interface parts shared by every kind of node (`@node/...`) | `libs/WWCP_Node/Frontend/` |
| HTTP, TLS, SSH, SFTP, DNS | `libs/Hermod/` |
| NTS and NTP; RFC 3161 time stamps; basics | `libs/Norn/`, `libs/Urdr/`, `libs/Styx/` |
| CBOR with units; signatures; one-time passwords | `libs/MetrologicalCBOR.NET/`, `libs/COSE.NET/`, `libs/TOTP.NET/` |
| The systemd units, as the program writes them | `deploy/` |

Fix a problem where it is, not by working around it here. Everything in `libs/` is
used by other programs too: a change there must hold for all of them.

## Rules to keep

**Names**

- The assembly is `cloud.charging.open.DownloadServer`. The project, the repository, the
  name in `--help`, the systemd units and `/opt/downloadservercli` keep the name
  DownloadServerCLI. The assembly's name is also in both workflows,
  `starts-and-answers.sh`, the CLI tests, the README, the systemd guide and `ExecStart=`.

**Switches**

- A switch counts for one start only. It overrides the `downloadServer` section of the
  configuration and is never written back.
- Check every switch before a systemd unit is written. A switch that cannot be followed
  ends the program with exit code 2 and says what to give instead.
- With `--systemd-unit` and `--systemd-socket`, do not check whether files exist: they may
  be credentials systemd only provides at the start (`/run/credentials/...`).
- A new switch needs the synopsis and the text in `Usage`, the parsing, a test, and the
  table in the README.

**Units**

- `deploy/downloadservercli.service` and `.socket` are generated. Do not edit them. Change
  `WWCP_Node` or `Program.cs`, write them again with `--systemd-unit` and
  `--systemd-socket` and no other switch, and commit the result. A test compares them.
- Shell scripts and units keep LF line endings; see `.gitattributes`.

**Security**

- The web interface and SSH listen on the loopback unless `--any` is given. The download
  port refuses requests without credentials unless `--anonymous-downloads` is given. Do
  not loosen a default.
- Never fall back to plain HTTP when TLS was asked for and there is no certificate.
- A running server writes `accounts/`, `certificates/`, `ssh/`, `files/`, `logs/`, `sftp/`,
  `configuration.json` and `known-servers.json` beside the solution. They hold password
  hashes and private keys. Never commit them, and do not delete them: they may belong to
  somebody's running server.

## Build and test

You need the .NET 11 SDK and Node.js 22.18 or newer (CI uses 24). The .NET build runs
`npm ci` and `npm run build` itself and embeds the web interface.
`-p:SkipFrontendBuild=true` leaves that out and embeds what an earlier build left.

```sh
dotnet build DownloadServerCLI.slnx --configuration Release
dotnet test DownloadServerCLITests/DownloadServerCLITests.csproj --configuration Release --no-build
dotnet test libs/DownloadServer/DownloadServerTests/DownloadServerTests.csproj --configuration Release --no-build
```

The web interface, in `libs/DownloadServer/DownloadServer/Frontend`:

```sh
npm run typecheck
npm run typecheck:test
npm test
```

- After a change in `WWCP_Node`, also run `libs/WWCP_Node/WWCP_Node_Tests`. It takes more
  than ten minutes, and Hermod's tests take longer still.
- For the whole solution, leave out the tests that ask real servers on the Internet:
  `--filter "TestCategory!=LiveDNS&TestCategory!=External&TestCategory!=LiveNetwork"`.
- On Linux, `.github/scripts/starts-and-answers.sh` starts the Release build, then
  publishes and downloads a file.
- To start a server by hand, give it ports and directories of its own, as that script does
  with `--port`, `--ssh-port`, `--download-port`, `--accounts`, `--certificates`,
  `--config` and `--log-file`.
- `WWCP_Core_Tests` does not build in this checkout, because it needs `WWCP_POI`. It is not
  part of the solution.

## Submodules and packages

- Commit in the submodule and push it first, then commit the new gitlink here. CI cannot
  check out a commit that was not pushed.
- `updateAndBuild.sh` moves every submodule to the tip of its `master`. Do not run it just
  to build: it changes what is tested here.
- After advancing submodules, build the whole solution and run the tests above, and name
  the new commits in the commit message.
- COSE.NET carries a MetrologicalCBOR.NET of its own. `MetrologicalCBORProject` in
  `Directory.Build.props` has every project build the one in `libs/` instead. Keep that: two
  copies are two types that do not match.
- Update a NuGet package in every project that uses it, across the submodules. TypeScript
  stays at 6.0.3.

## Style

Follow the code around you: block-scoped namespaces, `#region` sections, framework type
names (`String`, `Int32`, `Boolean`), aligned declarations, parameters in PascalCase, and
XML documentation. New source files start with the AGPL header of the existing ones. A
comment says why, not what. What the program says to its user is a plain sentence that
names the way out.

## Prepare the change

- Add a test that fails without the change.
- Update [README.md](README.md) and the systemd guide in the same commit when a switch, a
  default, a path or a port changes.
- Do not commit or push unless you are asked to. Work lands on `master`; push it to every
  remote that is configured (`git remote`), in the submodules as well.
- Follow [SECURITY.md](SECURITY.md) for vulnerabilities. Ask before a commit reveals one
  that is not fixed yet.
- State which checks you ran and which you left out.
