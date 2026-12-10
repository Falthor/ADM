using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Adm.Core.KeePass;
using KeePass.Plugins;

namespace AdmKeePassBridge
{
    /// <summary>
    /// KeePass plugin entry point. Listens on a named pipe restricted to the current
    /// Windows user and session, and answers only to the ADM executable.
    /// </summary>
    public sealed class AdmKeePassBridgeExt : Plugin
    {
        private IPluginHost _host;
        private EntryService _entries;
        private Thread _thread;
        private volatile bool _stopping;
        private string _pipeName;

        public override bool Initialize(IPluginHost host)
        {
            if (host == null)
            {
                return false;
            }

            _host = host;
            _entries = new EntryService(host);
            _pipeName = BridgeProtocol.PipeName(
                Environment.UserDomainName, Environment.UserName, Process.GetCurrentProcess().SessionId);

            _thread = new Thread(Listen) { IsBackground = true, Name = "ADM KeePass bridge" };
            _thread.Start();
            return true;
        }

        public override void Terminate()
        {
            _stopping = true;

            // Unblock WaitForConnection.
            try
            {
                using (var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.InOut))
                {
                    client.Connect(200);
                }
            }
            catch (Exception)
            {
                // Listener already gone.
            }
        }

        private void Listen()
        {
            while (!_stopping)
            {
                try
                {
                    using (var pipe = CreatePipe())
                    {
                        pipe.WaitForConnection();
                        if (_stopping)
                        {
                            return;
                        }

                        Serve(pipe);
                    }
                }
                catch (Exception ex)
                {
                    Trace.WriteLine("ADM KeePass bridge: " + ex);
                    Thread.Sleep(500);
                }
            }
        }

        private NamedPipeServerStream CreatePipe()
        {
            var security = new PipeSecurity();
            security.AddAccessRule(new PipeAccessRule(
                WindowsIdentity.GetCurrent().User, PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));

            return new NamedPipeServerStream(
                _pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.None, 4096, 4096, security);
        }

        private void Serve(NamedPipeServerStream pipe)
        {
            var reader = new StreamReader(pipe, new UTF8Encoding(false));
            var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

            string response;
            if (!IsAdmClient(pipe))
            {
                response = BridgeProtocol.ErrorResponse(Texts.T("ClientRefused"));
            }
            else
            {
                response = Handle(reader.ReadLine() ?? string.Empty);
            }

            writer.WriteLine(response);
            pipe.WaitForPipeDrain();
        }

        private string Handle(string request)
        {
            var parts = request.Split(' ');
            Texts.Language = BridgeProtocol.LanguageOf(parts);
            var database = BridgeProtocol.DatabaseOf(parts);
            switch (parts[0])
            {
                case BridgeProtocol.Ping:
                    return BridgeProtocol.Pong;
                case BridgeProtocol.Get when parts.Length >= 2:
                    return WaitForUnlock(database) ?? OnUiThread(() => _entries.Get(parts[1], database));
                case BridgeProtocol.Select:
                    return WaitForUnlock(database) ?? OnUiThread(() => _entries.Select(database));
                case BridgeProtocol.List:
                    return WaitForUnlock(database) ?? OnUiThread(() => _entries.List(database));
                default:
                    return BridgeProtocol.ErrorResponse(Texts.T("UnknownRequest"));
            }
        }

        /// <summary>Waits (off the UI thread) until the user has unlocked KeePass. Null when unlocked.</summary>
        private string WaitForUnlock(string database)
        {
            var deadline = DateTime.UtcNow + UnlockTimeout;
            var sawPrompt = false;
            while (DateTime.UtcNow < deadline && !_stopping)
            {
                // Ask KeePass to unlock only if no KeePass prompt has been shown yet: once the
                // user has closed one (Cancel), everything stops, with no other KeePass window.
                var prompt = !sawPrompt;
                var state = (UnlockState)_host.MainWindow.Invoke(new Func<UnlockState>(() => _entries.CheckUnlock(prompt, database)));
                switch (state)
                {
                    case UnlockState.Unlocked:
                        return null;
                    case UnlockState.DialogOpen:
                        // KeePass's own master password prompt (at start-up) is open: wait for it.
                        sawPrompt = true;
                        break;
                    case UnlockState.Locked:
                        // Our prompt, or KeePass's own one, was closed without unlocking.
                        return BridgeProtocol.Cancelled;
                }

                Thread.Sleep(500);
            }

            return BridgeProtocol.ErrorResponse(Texts.T("UnlockTimeout"));
        }

        private static readonly TimeSpan UnlockTimeout = TimeSpan.FromMinutes(3);

        private string OnUiThread(Func<string> action)
        {
            try
            {
                return (string)_host.MainWindow.Invoke(action);
            }
            catch (Exception ex)
            {
                return BridgeProtocol.ErrorResponse(ex.GetBaseException().Message);
            }
        }

        /// <summary>The pipe is already limited to this user; also require the caller to be ADM.exe.</summary>
        private static bool IsAdmClient(NamedPipeServerStream pipe)
        {
            if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out var pid))
            {
                return false;
            }

            try
            {
                using (var process = Process.GetProcessById((int)pid))
                {
                    return string.Equals(
                        Path.GetFileName(process.MainModule.FileName), "ADM.exe", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(IntPtr pipe, out uint clientProcessId);
    }
}
