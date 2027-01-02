/*
 * Copyright (c) 2026-2027 GraphDefined GmbH <achim.friedland@graphdefined.com>
 * This file is part of DownloadServerCLI <https://github.com/OpenChargingCloud/DownloadServerCLI>
 *
 * Licensed under the Affero GPL license, Version 3.0 (the "License");
 * you may not use this file except in compliance with the License.
 * You may obtain a copy of the License at
 *
 *     http://www.gnu.org/licenses/agpl.html
 *
 * Unless required by applicable law or agreed to in writing, software
 * distributed under the License is distributed on an "AS IS" BASIS,
 * WITHOUT WARRANTIES OR CONDITIONS OF ANY KIND, either express or implied.
 * See the License for the specific language governing permissions and
 * limitations under the License.
 */

#region Usings

using System.Diagnostics;
using System.Net;

using cloud.charging.open.protocols.WWCP.Node;
using cloud.charging.open.protocols.WWCP.Node.CommandLine;
using cloud.charging.open.protocols.WWCP.Node.TestKit;

#endregion

namespace cloud.charging.open.DownloadServer.CLI.Tests
{

    /// <summary>
    /// What DownloadServerCLI's entry point parses, refuses, writes into
    /// systemd units, and serves when started as a process.
    /// </summary>
    public class ProgramArgumentsTests
    {

        #region Helpers

        private static String RepositoryRoot
            => NodeProgram.RepositoryRoot("DownloadServerCLI.slnx");

        private static String EntryAssemblyPath
            => Path.Combine(Path.GetDirectoryName(typeof(Program).Assembly.Location)!, "cloud.charging.open.DownloadServer.dll");

        private static async Task<(Int32 ExitCode, String StdOut, String StdErr)> RunProcess(params String[] Arguments)
        {

            var psi = new ProcessStartInfo("dotnet") {
                          WorkingDirectory        = RepositoryRoot,
                          RedirectStandardOutput  = true,
                          RedirectStandardError   = true,
                          UseShellExecute         = false
                      };

            psi.ArgumentList.Add(EntryAssemblyPath);
            foreach (var arg in Arguments)
                psi.ArgumentList.Add(arg);

            using var process = Process.Start(psi)!;
            var stdoutTask    = process.StandardOutput.ReadToEndAsync();
            var stderrTask    = process.StandardError. ReadToEndAsync();

            await process.WaitForExitAsync();

            return (process.ExitCode, await stdoutTask, await stderrTask);

        }

        #endregion


        #region Valid switches override DownloadServerSettings

        [Test]
        public void ValidSwitches_OverrideSettingsForTheStart()
        {

            var stdout = new StringWriter();
            var stderr = new StringWriter();

            var exit = Program.ParseArguments([
                                                  "--download-port",    "9443",
                                                  "--download-listen",  "127.0.0.1",
                                                  "--files",            "custom-files",
                                                  "--areas",            "firmware,packages",
                                                  "--download-https",
                                                  "--download-url",     "https://firmware.example.org:9443/dl",
                                                  "--no-sftp-downloads",
                                                  "--anonymous-downloads"
                                              ],
                                              out _,
                                              out var overrides,
                                              stdout,
                                              stderr);

            Assert.That(exit, Is.Null, stderr.ToString());

            var applied = overrides(new DownloadServerSettings());

            Assert.Multiple(() => {
                Assert.That(applied.HTTPPort.ToUInt16(),       Is.EqualTo(9443));
                Assert.That(applied.HTTPListen.ToString(),     Is.EqualTo("127.0.0.1"));
                Assert.That(applied.Directory,                 Is.EqualTo("custom-files"));
                Assert.That(applied.Areas,                     Is.EqualTo(new[] { "firmware", "packages" }));
                Assert.That(applied.TLS?.Certificate?.IsStore, Is.True);
                Assert.That(applied.PublicURL?.ToString(),     Is.EqualTo("https://firmware.example.org:9443/dl/"));
                Assert.That(applied.HTTP,                      Is.True);
                Assert.That(applied.SFTP,                      Is.False);
                Assert.That(applied.AnonymousHTTP,             Is.True);
            });

            // --download-mtls + --download-mtls-known-only overlay cleanly on existing file TLS settings.
            var mtlsExit = Program.ParseArguments([ "--download-mtls", "--download-mtls-known-only" ],
                                                  out _,
                                                  out var mtlsOverrides,
                                                  stdout,
                                                  stderr);

            Assert.That(mtlsExit, Is.Null, stderr.ToString());

            var withFileCert = mtlsOverrides(new DownloadServerSettings {
                                                 TLS = new DownloadTLSConfiguration(new cloud.charging.open.protocols.WWCP.Node.Configuration.WebCertificateSource("cert.pem", "key.pem"))
                                             });

            Assert.Multiple(() => {
                Assert.That(withFileCert.TLS?.Certificate?.FullChain,          Is.EqualTo("cert.pem"));
                Assert.That(withFileCert.TLS?.EffectiveClientCertificates,     Is.EqualTo(DownloadClientCertificates.Required));
                Assert.That(withFileCert.TLS?.RequiresDownloaderAccount,       Is.True);
            });

        }

        #endregion

        #region Invalid switches are refused - including before --systemd-unit or --systemd-socket writes anything

        [TestCase("--download-prot,443")]
        [TestCase("--download-port,0")]
        [TestCase("--download-port,abc")]
        [TestCase("--download-listen,not-an-ip")]
        [TestCase("--files")]
        [TestCase("--areas,UpperCase")]
        [TestCase("--areas,logs")]
        [TestCase("--areas,firmware,firmware")]
        [TestCase("--download-https,--download-https-cert,/etc/ssl/cert.pem")]
        [TestCase("--download-https-key,/etc/ssl/key.pem")]
        [TestCase("--download-mtls,--download-mtls-optional")]
        [TestCase("--download-mtls-ca,/etc/ssl/client-ca.pem")]
        [TestCase("--download-mtls-known-only")]
        [TestCase("--download-url,ftp://firmware.example.org/")]
        [TestCase("--download-url,https://cs001:secret@firmware.example.org/")]
        public void InvalidSwitches_ReturnExitCode2_EvenWithSystemdUnitOrSocket(String CsvArgs)
        {

            var rawArgs = CsvArgs.Split(',', StringSplitOptions.RemoveEmptyEntries);

            foreach (var prefix in new String[][] { [], [ "--systemd-unit" ], [ "--systemd-socket" ] })
            {

                var stdout = new StringWriter();
                var stderr = new StringWriter();
                var args   = prefix.Concat(rawArgs).ToArray();

                var exit   = Program.ParseArguments(args, out _, out _, stdout, stderr);

                Assert.Multiple(() => {
                    Assert.That(exit, Is.EqualTo(2), $"Expected exit 2 for: {String.Join(' ', args)}");
                    Assert.That(stdout.ToString(), Does.Not.Contain("[Service]").And.Not.Contain("[Socket]"),
                                $"Must not emit a systemd unit on invalid arguments: {String.Join(' ', args)}");
                });

            }

        }

        #endregion

        #region --systemd-unit and --systemd-socket match deploy/ and support LoadCredential paths & privileged ports

        [Test]
        public async Task SystemdUnits_MatchDeployFiles_AndAcceptFutureCredentialPathsAndPrivilegedPorts()
        {

            var expectedService = (await File.ReadAllTextAsync(Path.Combine(RepositoryRoot, "deploy", "downloadservercli.service"))).Replace("\r\n", "\n");
            var expectedSocket  = (await File.ReadAllTextAsync(Path.Combine(RepositoryRoot, "deploy", "downloadservercli.socket"))). Replace("\r\n", "\n");

            var (serviceExit, serviceOut, serviceErr) = await RunProcess("--systemd-unit");
            var (socketExit,  socketOut,  socketErr)  = await RunProcess("--systemd-socket");

            Assert.Multiple(() => {
                Assert.That(serviceExit,                       Is.Zero, serviceErr);
                Assert.That(serviceOut.Replace("\r\n", "\n"),  Is.EqualTo(expectedService));
                Assert.That(socketExit,                        Is.Zero, socketErr);
                Assert.That(socketOut.Replace("\r\n", "\n"),   Is.EqualTo(expectedSocket));
            });

            // LoadCredential PEM paths do not exist when the unit is generated, and port 443 adds CAP_NET_BIND_SERVICE + ReadWritePaths.
            var unitOut = new StringWriter();
            var unitErr = new StringWriter();
            var code    = Program.ParseArguments([
                                                     "--systemd-unit",
                                                     "--any",
                                                     "--download-port",       "443",
                                                     "--files",               "/srv/downloads",
                                                     "--download-https-cert", "/run/credentials/downloadservercli.service/fullchain.pem",
                                                     "--download-https-key",  "/run/credentials/downloadservercli.service/privkey.pem",
                                                     "--download-mtls",
                                                     "--download-mtls-ca",    "/run/credentials/downloadservercli.service/client-ca.pem",
                                                     "--download-url",        "https://downloads.example.org/"
                                                 ],
                                                 out _,
                                                 out _,
                                                 unitOut,
                                                 unitErr);

            Assert.Multiple(() => {
                Assert.That(code,               Is.Zero, unitErr.ToString());
                Assert.That(unitOut.ToString(), Does.Contain("CAP_NET_BIND_SERVICE"));
                Assert.That(unitOut.ToString(), Does.Contain("ReadWritePaths=/srv/downloads"));
                Assert.That(unitOut.ToString(), Does.Contain("--download-https-cert /run/credentials/downloadservercli.service/fullchain.pem"));
                Assert.That(unitOut.ToString(), Does.Contain("--download-mtls-ca /run/credentials/downloadservercli.service/client-ca.pem"));
            });

            var sockOut  = new StringWriter();
            var sockCode = Program.ParseArguments([ "--systemd-socket", "--any", "--download-port", "443", "--download-listen", "127.0.0.1" ],
                                                  out _,
                                                  out _,
                                                  sockOut,
                                                  unitErr);

            Assert.Multiple(() => {
                Assert.That(sockCode,           Is.Zero);
                Assert.That(sockOut.ToString(), Does.Contain("ListenStream=127.0.0.1:443"));
            });

        }

        #endregion

        #region The compiled program starts and answers on this platform

        [Test]
        public async Task TheProgramStartsAndAnswersOnLoopback()
        {

            var tempDir = Path.Combine(Path.GetTempPath(), "downloadserver-cli-" + Guid.NewGuid().ToString("N")[..12]);
            Directory.CreateDirectory(tempDir);

            try
            {

                var webPort      = TestPorts.Free().ToUInt16();
                var sshPort      = TestPorts.Free().ToUInt16();
                var downloadPort = TestPorts.Free().ToUInt16();
                var configPath   = Path.Combine(tempDir, "configuration.json");

                await File.WriteAllTextAsync(configPath, """
                {
                  "nts": { "groups": { "legal": { "enabled": false } } },
                  "downloadServer": { "httpListen": "127.0.0.1" }
                }
                """);

                var psi = new ProcessStartInfo("dotnet") {
                              WorkingDirectory       = RepositoryRoot,
                              RedirectStandardInput  = true,
                              RedirectStandardOutput = true,
                              RedirectStandardError  = true,
                              UseShellExecute        = false
                          };

                foreach (var arg in new[] {
                    EntryAssemblyPath,
                    "--port",           webPort.ToString(),
                    "--ssh-port",       sshPort.ToString(),
                    "--download-port",  downloadPort.ToString(),
                    "--accounts",       Path.Combine(tempDir, "accounts"),
                    "--certificates",   Path.Combine(tempDir, "certificates"),
                    "--config",         configPath,
                    "--log-file",       Path.Combine(tempDir, "logs")
                })
                    psi.ArgumentList.Add(arg);

                using var process = Process.Start(psi)!;
                process.StandardInput.Close();

                try
                {

                    using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(2) };
                    HttpResponseMessage? index = null;

                    var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
                    while (DateTimeOffset.UtcNow < deadline && !process.HasExited)
                    {
                        try
                        {
                            index = await web.GetAsync($"http://127.0.0.1:{webPort}/");
                            if (index.StatusCode == HttpStatusCode.OK)
                                break;
                        }
                        catch (HttpRequestException) { }
                        catch (TaskCanceledException) { }

                        await Task.Delay(200);
                    }

                    Assert.That(index, Is.Not.Null, "The download server never answered on its web port.");
                    Assert.That(index!.StatusCode, Is.EqualTo(HttpStatusCode.OK));
                    Assert.That(await index.Content.ReadAsStringAsync(), Does.Contain("<title>Download Server</title>"));

                    var apiResp  = await web.GetAsync($"http://127.0.0.1:{webPort}/api/v1/downloadServer");
                    var anonResp = await web.GetAsync($"http://127.0.0.1:{downloadPort}/firmware/station.bin");

                    Assert.Multiple(() => {
                        Assert.That(apiResp.StatusCode,  Is.EqualTo(HttpStatusCode.Unauthorized));
                        Assert.That(anonResp.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
                    });

                }
                finally
                {
                    if (!process.HasExited)
                    {
                        process.Kill(entireProcessTree: true);
                        await process.WaitForExitAsync();
                    }
                }

            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch (Exception) { }
            }

        }

        #endregion

    }

}
