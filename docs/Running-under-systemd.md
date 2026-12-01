# Running the download server under systemd

This guide installs the download server on a Linux machine as a systemd
service, in the order the steps are done. What a node does differently when
systemd starts it is in the README of WWCP_Node,
[Running under systemd](../libs/WWCP_Node/README.md#running-under-systemd).
This page is about the download server.

Started by systemd, the download server has no prompt at the console. Its
command line is served over SSH alone, on port 22365. Bring your own SSH key to
the first start, as below, and you can type at it from the moment it runs.


## What it needs

- **To build it:** the .NET 11 SDK, Node.js (the web interface is built by
  npm and embedded into the binary) and a clone with its submodules, as in
  [Getting it](../README.md#getting-it). The machine you build on can be the
  Linux machine itself or any other one, since `--runtime linux-x64`
  publishes for Linux from Windows too.
- **To run it:** Linux with systemd, x64, and the .NET 11 runtime. If you
  publish with `--self-contained`, the runtime comes with the binary and
  nothing needs to be installed.
- **The ports:**
  - 8365: the files by HTTP GET, on every address - what the charging
    stations fetch.
  - 2365: the web interface and the JSON API.
  - 22365: SSH - the command line, and the files over SFTP.

  The web interface and SSH listen on the loopback alone unless `--any` is
  given. Open in the firewall what is to be reached from elsewhere.


## 1. Build and publish

Publish into `/opt/downloadservercli`, or into a directory you copy there:

```
dotnet publish DownloadServerCLI --configuration Release --runtime linux-x64 --output /opt/downloadservercli
```

`/opt/downloadservercli` holds nothing but the program. The service never
writes there, and an update replaces it as a whole.


## 2. Bring your SSH key

Copy your public key to the machine, where the unit can name it:

```
mkdir -p /etc/downloadservercli
cp you.pub /etc/downloadservercli/
```

It is read at the first start and becomes the key of the account `root`. With
it, no password and no private key is made up that would have to be fetched
from the machine afterwards.


## 3. Write the unit

`--systemd-unit` writes the unit instead of starting the download server. The
unit then starts it with the rest of the command line, as given here:

```
/opt/downloadservercli/DownloadServerCLI --systemd-unit --any --authorize-ssh-key root=/etc/downloadservercli/you.pub > /etc/systemd/system/downloadservercli.service
systemctl daemon-reload
```

- **`--any`** lets the web interface and SSH - and with it SFTP - listen on
  every address rather than the loopback alone. The download port listens on
  every address either way.
- **[`deploy/downloadservercli.service`](../deploy/downloadservercli.service)**
  is the unit as `--systemd-unit` writes it with no other switch: the web
  interface and SSH on the loopback only, no key. Copied to
  `/etc/systemd/system/` as it is, it works too.
- **Any switch of `--help`** can go on that line: those of every node
  (`--port`, `--ssh-port`, ...) and the download server's own
  (`--download-port`, `--areas`, `--download-url`, ...). A port below 1024 -
  `--download-port 80` - gives the unit the one capability to bind it, and
  nothing more. Change the line, write the unit again and run
  `systemctl daemon-reload`.
- **`--files <directory>`** elsewhere than beside the configuration is made
  writable by the unit (`ReadWritePaths=`) - see
  [The files elsewhere](#the-files-elsewhere).
- **A download port the configuration file sets** instead of `--download-port`
  is not known when the unit is written, so the capability for a port below
  1024 is missing. Give that port as a switch on this line.


## 4. Let systemd hold the ports

Better still, systemd binds the ports itself and hands them to the download
server when it starts it (socket activation). `--systemd-socket` writes that
`.socket` unit. Give it the same switches as in step 3:

```
/opt/downloadservercli/DownloadServerCLI --systemd-socket --any > /etc/systemd/system/downloadservercli.socket
systemctl daemon-reload
```

It holds the web interface and SSH - on 127.0.0.1, or on every address with
`--any` - and the download port: that of `--download-port` on the address of
`--download-listen`, on every address as without them, and none with
`--no-http-downloads`.
[`deploy/downloadservercli.socket`](../deploy/downloadservercli.socket) is the
unit as it writes it with no other switch.

The download server takes each socket by its port, and the journal says which
it took (`The download port accepts on the socket systemd handed over: ...`).
So:

- **A download port below 1024** - `--download-port 443` - needs no capability
  of the service: systemd binds it.
- **A restart refuses nobody.** The ports stay bound while the download server
  stops and starts - for an update, or a renewed certificate. A charging
  station connecting meanwhile waits in the socket rather than being refused,
  and its firmware update does not fail for it.
- **A port the configuration file sets** differently from the switches needs
  a `ListenStream=` line of its own in the socket unit; a socket no listener
  takes is said in the journal as a warning.

Without the socket unit, the download server binds its ports itself, and the
unit of step 3 gives it the capability for one below 1024.


## 5. Start it

```
systemctl enable --now downloadservercli.socket downloadservercli.service
systemctl status downloadservercli
journalctl -u downloadservercli -f
```

Without the socket unit of step 4, `systemctl enable --now downloadservercli`
alone.

`systemctl status` shows the download server as `active (running)` once it
listens, because the unit is `Type=notify`. `journalctl -u downloadservercli -p
warning` shows the warnings alone.

Then sign in:

```
ssh -p 22365 root@127.0.0.1
```

From elsewhere, with `--any`, use the machine's name instead of `127.0.0.1`.
The banner in the journal prints the fingerprint of the download server's SSH
host key, to compare with what `ssh` asks the first time.

**The web interface's password.** The first start makes up a password for
`root` and keeps it out of the journal. It is in
`/var/lib/downloadservercli/first-start.txt`, readable by root alone: read it
once with `sudo cat`, then remove the file. A first start without
`--authorize-ssh-key` puts a made-up private key in that file too. Replace it
with your own key (`sshKeys root add ...`, then `sshKeys root remove ...` over
SSH).


## 6. Publish the first files

As anywhere else - see [Areas and files](../README.md#areas-and-files):

- on the **Files** page of the web interface, or by the JSON API;
- over SFTP: `sftp -P 22365 root@downloads.example.org`, then
  `put station-4.2.1.bin /firmware/`;
- by hand, as root, into the area's directory:
  `cp station-4.2.1.bin /var/lib/downloadservercli/files/firmware/`.

The charging stations then fetch `http://downloads.example.org:8365/firmware/station-4.2.1.bin`,
with the credentials of a downloader (`downloaders add <name>` over SSH), or
without any where `--anonymous-downloads` is given.


## Where its files are

- **`/var/lib/downloadservercli`:** what the download server keeps - its
  configuration, the accounts and downloaders, the certificates, its SSH host
  key, and below `files/` the areas with their files and the record of the
  downloads. This is what to back up. It survives restarts and updates of the
  binary.
- **`/var/log/downloadservercli`:** its log files, one per day.
- **The journal:** everything it says while it runs.

The service runs as a user systemd makes up for it (`DynamicUser=yes`). That
user may write in those directories and nowhere else. With `DynamicUser=` the
state directory is really `/var/lib/private/downloadservercli`, and
`/var/lib/downloadservercli` is a link to it.

### The files elsewhere

`--files /srv/downloads` on the line of step 3 puts the areas there instead,
and the unit makes that directory writable to the service
(`ReadWritePaths=/srv/downloads`). Writable is not owned, though: the made-up
user owns only what systemd makes for it. Either keep the files below
`/var/lib/downloadservercli` - a relative `--files`, `--files downloads`, is
beside the configuration there and needs nothing -, or give the directory to a
user of its own and run the service as that user in a drop-in
(`systemctl edit downloadservercli`):

```
[Service]
DynamicUser=no
User=downloads
```


## Downloads over HTTPS with certbot's certificate

The user of the service may not read `/etc/letsencrypt/live/`. Hand the
certificate and its key to the service with `LoadCredential=`, which systemd
copies for it at every start to `/run/credentials/downloadservercli.service/`.

The download server's own switches are not checked when the unit is written,
so they name those copies on the line of step 3 - with the port charging
stations expect and the URL they reach it at:

```
/opt/downloadservercli/DownloadServerCLI --systemd-unit --any --authorize-ssh-key root=/etc/downloadservercli/you.pub --download-port 443 --download-https-cert /run/credentials/downloadservercli.service/fullchain.pem --download-https-key /run/credentials/downloadservercli.service/privkey.pem --download-url https://downloads.example.org/ > /etc/systemd/system/downloadservercli.service
/opt/downloadservercli/DownloadServerCLI --systemd-socket --any --download-port 443 > /etc/systemd/system/downloadservercli.socket
systemctl daemon-reload
```

The second line is for the socket unit of step 4, which then holds 443.

The credentials go into a drop-in of their own, which stays when the unit is
written again:

```
systemctl edit downloadservercli
```

```
[Service]
LoadCredential=fullchain.pem:/etc/letsencrypt/live/downloads.example.org/fullchain.pem
LoadCredential=privkey.pem:/etc/letsencrypt/live/downloads.example.org/privkey.pem
```

Then:

```
systemctl restart downloadservercli
```

Make `systemctl restart downloadservercli` certbot's deploy hook, so that the
copies of a renewed certificate are made and read - `systemctl reload` is not
enough, as systemd copies the credentials only at a start. With the socket unit
of step 4 the restart refuses no download.

**The web interface over HTTPS** is another matter: `--https-cert` and
`--https-key` are every node's switches, and they refuse a file that is not
there yet - so not on the line of step 3. Put the command line with them into
the same drop-in, after an empty `ExecStart=` that clears the unit's own:

```
[Service]
LoadCredential=fullchain.pem:/etc/letsencrypt/live/downloads.example.org/fullchain.pem
LoadCredential=privkey.pem:/etc/letsencrypt/live/downloads.example.org/privkey.pem
ExecStart=
ExecStart=/opt/downloadservercli/DownloadServerCLI --any --authorize-ssh-key root=/etc/downloadservercli/you.pub --download-port 443 --download-https-cert /run/credentials/downloadservercli.service/fullchain.pem --download-https-key /run/credentials/downloadservercli.service/privkey.pem --download-url https://downloads.example.org/ --https-cert /run/credentials/downloadservercli.service/fullchain.pem --https-key /run/credentials/downloadservercli.service/privkey.pem
```

The unit written with `--download-port 443` keeps its capability to bind it;
with the socket unit of step 4, systemd binds 443 anyway.


## Updating

Publish the new build over the old one and restart:

```
systemctl stop downloadservercli
dotnet publish DownloadServerCLI --configuration Release --runtime linux-x64 --output /opt/downloadservercli
systemctl start downloadservercli
```

What is in `/var/lib/downloadservercli` stays as it is - the files offered
too. With the socket unit, the ports stay bound during the update. Write the
units again, as in steps 3 and 4, only when the command line changes, or when
a new version's units differ from
[`deploy/downloadservercli.service`](../deploy/downloadservercli.service) and
[`deploy/downloadservercli.socket`](../deploy/downloadservercli.socket); then
`systemctl daemon-reload`. A drop-in made with `systemctl edit` stays as well.

`systemctl reload downloadservercli` makes the download server read again,
without a restart, what it keeps in files and may change while it runs: the
log file, opened anew for logrotate, and the certificate store. The
configuration file is not read again; a change there needs a restart.


## Removing it

```
systemctl disable --now downloadservercli.service downloadservercli.socket
rm /etc/systemd/system/downloadservercli.service /etc/systemd/system/downloadservercli.socket
rm -r /etc/systemd/system/downloadservercli.service.d
systemctl daemon-reload
rm -r /opt/downloadservercli /etc/downloadservercli
```

What it kept - the files offered among it - stays in
`/var/lib/private/downloadservercli` and `/var/log/private/downloadservercli`
until you delete it yourself.


## When it does not start

`systemctl status downloadservercli` and `journalctl -u downloadservercli -n 50`
say why. Exit codes 1 and 2 are not restarted: a command line or a
configuration the download server refused, or a port that somebody else
holds - such as 443 without the capability and without the socket unit,
where the configuration file rather than `--download-port` set it. Starting again would change none of
them. Fix what the journal names, then `systemctl restart downloadservercli`.

A crash is restarted after five seconds.
