using System.Xml.Linq;
using FluentAssertions;
using ZeroStart.Core.Input;

namespace ZeroStart.Core.Tests.Input;

public sealed class ElevatedHookProtocolTests
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
    private const string Sid = "S-1-5-21-1111111111-2222222222-3333333333-1001";

    [Fact]
    public void PipeName_uses_the_session_id()
    {
        ElevatedHookProtocol.PipeName(1).Should().Be("ZeroStart.ElevatedHook.1");
        ElevatedHookProtocol.PipeName(23).Should().Be("ZeroStart.ElevatedHook.23");
    }

    [Fact]
    public void Hello_roundtrips()
    {
        string line = ElevatedHookProtocol.FormatHello(ElevatedHookProtocol.Version, "1.0.1");
        line.Should().Be("hello 1 1.0.1");
        ElevatedHookProtocol.TryParseHello(line, out int protocol, out string version).Should().BeTrue();
        protocol.Should().Be(1);
        version.Should().Be("1.0.1");
    }

    [Fact]
    public void Hello_with_a_different_protocol_and_version_still_parses()
    {
        // El protocolo/versión distinto lo decide quien llama; el parseo solo valida el formato.
        ElevatedHookProtocol.TryParseHello("hello 2 9.9.9", out int protocol, out string version).Should().BeTrue();
        protocol.Should().Be(2);
        version.Should().Be("9.9.9");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("hello 1")]
    [InlineData("hello 1 ")]
    [InlineData("hello  1 1.0.1")]
    [InlineData("hello 1 1.0.1 extra")]
    [InlineData("hello x 1.0.1")]
    [InlineData("hello 0 1.0.1")]
    [InlineData("hello -1 1.0.1")]
    [InlineData("hello +1 1.0.1")]
    [InlineData("hello 99999999999 1.0.1")]
    [InlineData("Hello 1 1.0.1")]
    [InlineData("tap")]
    [InlineData("go")]
    [InlineData("hello 1 1.0\t1")]
    [InlineData("hello 1 1.0.1\r")]
    public void Hello_rejects_invalid_lines(string? line)
    {
        ElevatedHookProtocol.TryParseHello(line, out int protocol, out string version).Should().BeFalse();
        protocol.Should().Be(0);
        version.Should().BeEmpty();
    }

    [Fact]
    public void Hello_rejects_a_huge_line()
    {
        ElevatedHookProtocol.TryParseHello("hello 1 " + new string('a', 500), out _, out _).Should().BeFalse();
    }

    [Fact]
    public void Tap_and_go_are_exact()
    {
        ElevatedHookProtocol.IsTap("tap").Should().BeTrue();
        ElevatedHookProtocol.IsTap("tap ").Should().BeFalse();
        ElevatedHookProtocol.IsTap("TAP").Should().BeFalse();
        ElevatedHookProtocol.IsTap(null).Should().BeFalse();
        ElevatedHookProtocol.IsGo("go").Should().BeTrue();
        ElevatedHookProtocol.IsGo("gone").Should().BeFalse();
        ElevatedHookProtocol.IsGo("").Should().BeFalse();
    }

    [Fact]
    public void AppVersion_is_three_numbers()
    {
        ElevatedHookProtocol.AppVersion.Split('.').Should().HaveCount(3).And.OnlyContain(p => p.All(char.IsDigit));
        ElevatedHookProtocol.TryParseHello(ElevatedHookProtocol.FormatHello(1, ElevatedHookProtocol.AppVersion), out _, out _).Should().BeTrue();
    }

    [Fact]
    public void Install_paths_live_under_program_files()
    {
        const string pf = @"C:\Program Files";
        ElevatedHookProtocol.InstallDirectory(pf).Should().Be(@"C:\Program Files\ZeroStart\ElevatedHook");
        ElevatedHookProtocol.InstalledExePath(pf).Should().Be(@"C:\Program Files\ZeroStart\ElevatedHook\ZeroStart.exe");
        ElevatedHookProtocol.TaskName.Should().Be(@"\ZeroStart\ElevatedHook");
    }

    [Theory]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\ZeroStart.exe", true)]
    [InlineData(@"c:\program files\zerostart\elevatedhook\ZEROSTART.EXE", true)]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\..\ElevatedHook\ZeroStart.exe", true)]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\Other.exe", false)]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\sub\ZeroStart.exe", false)]
    [InlineData(@"C:\Program Files\ZeroStart\ZeroStart.exe", false)]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\..\ZeroStart.exe", false)]
    [InlineData(@"C:\Program Files (x86)\ZeroStart\ElevatedHook\ZeroStart.exe", false)]
    [InlineData(@"C:\Users\x\AppData\Local\Temp\Program Files\ZeroStart\ElevatedHook\ZeroStart.exe", false)]
    [InlineData(@"C:\Program Files\ZeroStart\ElevatedHook\ZeroStart.exe.evil", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void IsInstalledExe_requires_the_exact_path(string? path, bool expected)
    {
        ElevatedHookProtocol.IsInstalledExe(path, @"C:\Program Files").Should().Be(expected);
    }

    [Fact]
    public void IsInstalledExe_without_program_files_is_false()
    {
        ElevatedHookProtocol.IsInstalledExe(@"C:\x\ZeroStart.exe", "").Should().BeFalse();
    }

    [Fact]
    public void TaskXml_has_the_expected_values()
    {
        const string exe = @"C:\Program Files\ZeroStart\ElevatedHook\ZeroStart.exe";
        string xml = ElevatedHookProtocol.TaskXml(Sid, exe);

        xml.Should().StartWith("<?xml version=\"1.0\" encoding=\"UTF-16\"?>");
        var doc = XDocument.Parse(xml);
        var task = doc.Root!;
        task.Name.Should().Be(Ns + "Task");

        var principal = task.Element(Ns + "Principals")!.Element(Ns + "Principal")!;
        principal.Element(Ns + "UserId")!.Value.Should().Be(Sid);
        principal.Element(Ns + "LogonType")!.Value.Should().Be("InteractiveToken");
        principal.Element(Ns + "RunLevel")!.Value.Should().Be("HighestAvailable");

        var settings = task.Element(Ns + "Settings")!;
        settings.Element(Ns + "MultipleInstancesPolicy")!.Value.Should().Be("IgnoreNew");
        settings.Element(Ns + "DisallowStartIfOnBatteries")!.Value.Should().Be("false");
        settings.Element(Ns + "StopIfGoingOnBatteries")!.Value.Should().Be("false");
        settings.Element(Ns + "AllowStartOnDemand")!.Value.Should().Be("true");
        settings.Element(Ns + "ExecutionTimeLimit")!.Value.Should().Be("PT0S");
        settings.Element(Ns + "Priority")!.Value.Should().Be("4");
        settings.Element(Ns + "Enabled")!.Value.Should().Be("true");
        settings.Element(Ns + "Hidden")!.Value.Should().Be("false");

        task.Element(Ns + "Triggers").Should().BeNull("solo se inicia bajo demanda");

        var exec = task.Element(Ns + "Actions")!.Element(Ns + "Exec")!;
        exec.Element(Ns + "Command")!.Value.Should().Be(exe);
        exec.Element(Ns + "Arguments")!.Value.Should().Be("--elevated-hook");
        task.Element(Ns + "Actions")!.Elements().Should().HaveCount(1);
    }

    [Fact]
    public void TaskXml_escapes_special_characters()
    {
        const string exe = @"C:\Program Files\A&B <x>\ZeroStart.exe";
        var doc = XDocument.Parse(ElevatedHookProtocol.TaskXml("S-1-5-<&>", exe));
        doc.Descendants(Ns + "Command").Single().Value.Should().Be(exe);
        doc.Descendants(Ns + "UserId").Single().Value.Should().Be("S-1-5-<&>");
    }

    [Fact]
    public void TaskXml_roundtrips_as_utf16_file()
    {
        // Se escribe con Encoding.Unicode (UTF-16 LE con BOM): debe volver a parsear con la declaración UTF-16.
        string path = Path.Combine(Path.GetTempPath(), "zs-task-" + Guid.NewGuid().ToString("N") + ".xml");
        try
        {
            File.WriteAllText(path, ElevatedHookProtocol.TaskXml(Sid, @"C:\x\ZeroStart.exe"), System.Text.Encoding.Unicode);
            XDocument.Load(path).Root!.Name.Should().Be(Ns + "Task");
        }
        finally { File.Delete(path); }
    }
}
