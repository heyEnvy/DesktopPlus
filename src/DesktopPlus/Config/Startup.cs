using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace DesktopPlus.Config;

internal static class Startup
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "DesktopPlus";
    private const string OldName = "DuskBar";

    public static void Apply(bool enabled)
    {
        try
        {
            RemoveOldName();
            if (!enabled)
            {
                SchTasks("/delete", "/tn", Name, "/f");
                SetRunKey(false);
                return;
            }

            if (CreateTask())
            {
                SetRunKey(false);
            }
            else
            {
                Log.Error("Could not create the sign-in task; using the Run key", null);
                SetRunKey(true);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Could not update startup entry", ex);
        }
    }

    private static bool CreateTask()
    {
        string user = SecurityElement.Escape(WindowsIdentity.GetCurrent().Name);
        string exe = SecurityElement.Escape(AppPaths.ExePath);

        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Starts Desktop+ when you sign in.</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger></Triggers>
              <Principals>
                <Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{exe}</Command></Exec></Actions>
            </Task>
            """;

        string file = Path.Combine(Path.GetTempPath(), "desktopplus-task.xml");
        File.WriteAllText(file, xml, Encoding.Unicode);
        try
        {
            return SchTasks("/create", "/tn", Name, "/xml", file, "/f") == 0;
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static int SchTasks(params string[] args)
    {
        var info = new ProcessStartInfo("schtasks.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (string arg in args)
        {
            info.ArgumentList.Add(arg);
        }

        using Process process = Process.Start(info)!;
        process.WaitForExit();
        return process.ExitCode;
    }

    private static void RemoveOldName()
    {
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
        {
            key.DeleteValue(OldName, false);
        }

        if (SchTasks("/query", "/tn", OldName) == 0)
        {
            SchTasks("/delete", "/tn", OldName, "/f");
        }
    }

    private static void SetRunKey(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
        {
            key.SetValue(Name, $"\"{AppPaths.ExePath}\"");
        }
        else
        {
            key.DeleteValue(Name, false);
        }
    }
}
