using System.IO.Pipes;
using System.Text;
using Adm.Core.KeePass;

namespace Adm.Core.Tests;

public class KeePassBridgeClientTests
{
    [Fact]
    public void ParseResponse_Ok()
    {
        var line = BridgeProtocol.OkResponse("jdoe", "p@ss word", "0123456789ABCDEF0123456789ABCDEF", "CyberArk\\PSM");
        var entry = KeePassBridgeClient.ParseResponse(line);
        Assert.Equal("jdoe", entry.Credential.UserName);
        Assert.Equal("p@ss word", entry.Credential.Password);
        Assert.Equal("0123456789ABCDEF0123456789ABCDEF", entry.UuidHex);
        Assert.Equal("CyberArk\\PSM", entry.Path);
        Assert.DoesNotContain("p@ss", entry.Credential.ToString());
    }

    [Fact]
    public void ParseResponse_ErrorCarriesMessage()
    {
        var ex = Assert.Throws<KeePassException>(() => KeePassBridgeClient.ParseResponse(BridgeProtocol.ErrorResponse("Sélection annulée.")));
        Assert.Equal("Sélection annulée.", ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("OK !!! x y z")]
    public void ParseResponse_Garbage_Throws(string? line)
    {
        Assert.Throws<KeePassException>(() => KeePassBridgeClient.ParseResponse(line));
    }

    [Fact]
    public async Task GetAsync_TalksToPluginOverPipe()
    {
        var pipeName = "adm-test-" + Guid.NewGuid().ToString("N");
        string? received = null;
        var server = Task.Run(async () =>
        {
            await using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            await pipe.WaitForConnectionAsync();
            using var reader = new StreamReader(pipe, new UTF8Encoding(false), leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { NewLine = "\n", AutoFlush = true };
            received = await reader.ReadLineAsync();
            await writer.WriteLineAsync(BridgeProtocol.OkResponse("jdoe", "secret", "AB", "PSM"));
        });

        var client = new KeePassBridgeClient("", "", pipeName);
        var entry = await client.GetAsync("AB");
        await server;

        Assert.Equal("GET AB fr", received);
        Assert.Equal("secret", entry.Credential.Password);
    }

    [Fact]
    public async Task GetAsync_NoPluginAndNoKeePass_ExplainsWhatToConfigure()
    {
        var client = new KeePassBridgeClient("", "", "adm-test-none-" + Guid.NewGuid().ToString("N"));
        var ex = await Assert.ThrowsAsync<KeePassException>(() => client.GetAsync("AB"));
        Assert.Contains("KeePass.exe introuvable", ex.Message);
    }

    [Fact]
    public void PipeName_IsPerUserAndSession()
    {
        Assert.Equal("ADM.KeePassBridge.CORP.jdoe.3", BridgeProtocol.PipeName("CORP", "jdoe", 3));
    }

    [Fact]
    public void LanguageToken_DefaultsToFrench()
    {
        Assert.Equal("en", BridgeProtocol.LanguageOf("SELECT en".Split(' ')));
        Assert.Equal("fr", BridgeProtocol.LanguageOf("GET AB".Split(' ')));
        Assert.Equal("fr", BridgeProtocol.LanguageOf("PING".Split(' ')));
    }
}
