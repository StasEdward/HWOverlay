using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace HWOverlay.App;

/// <summary>Starts the app at logon through Task Scheduler, which gives administrator rights without a UAC prompt.</summary>
internal static class Autostart
{
    private const string TaskName = "HWOverlay";

    /// <summary>
    /// Only from Program Files: if ordinary programs could replace the exe,
    /// the task would hand them administrator rights.
    /// </summary>
    public static bool IsAvailable
        => Environment.ProcessPath is { } exe
           && exe.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static bool IsEnabled => Run("/Query", "/TN", TaskName).ExitCode == 0;

    /// <returns>Null on success, otherwise the error.</returns>
    public static string? Enable()
    {
        string exe = Environment.ProcessPath!;
        // Next to the exe, not in Temp: other programs must not be able to change it before it is read.
        string file = Path.Combine(Path.GetDirectoryName(exe)!, "autostart.xml");
        try
        {
            File.WriteAllText(file, Definition(exe, WindowsIdentity.GetCurrent().Name), Encoding.Unicode);
            (int code, string error) = Run("/Create", "/TN", TaskName, "/XML", file, "/F");
            return code == 0 ? null : error;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return e.Message;
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <returns>Null on success, otherwise the error.</returns>
    public static string? Disable()
    {
        (int code, string error) = Run("/Delete", "/TN", TaskName, "/F");
        return code == 0 ? null : error;
    }

    private static (int ExitCode, string Error) Run(params string[] arguments)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments)
        {
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
        };
        using Process process = Process.Start(info)!;
        process.OutputDataReceived += (_, _) => { };
        process.BeginOutputReadLine();
        string error = process.StandardError.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, error.Trim());
    }

    /// <summary>PT0S removes the default limit that stops a task after three days.</summary>
    private static string Definition(string exe, string user) => $"""
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <Triggers>
            <LogonTrigger><UserId>{SecurityElement.Escape(user)}</UserId></LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>{SecurityElement.Escape(user)}</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
          </Settings>
          <Actions Context="Author">
            <Exec><Command>{SecurityElement.Escape(exe)}</Command></Exec>
          </Actions>
        </Task>
        """;
}
