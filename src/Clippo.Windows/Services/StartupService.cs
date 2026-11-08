using System;
using System.IO;
using Microsoft.Win32;

namespace Clippo.Services;

public static class StartupService
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Clippo";

    public static bool IsEnabled()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: false);
        string? value = key?.GetValue(ValueName, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
        return string.Equals(value, GetStartupCommand(), StringComparison.OrdinalIgnoreCase);
    }

    public static void SetEnabled(bool enabled)
    {
        // Validar antes de abrir una clave de escritura evita registrar dotnet o un host de pruebas.
        string command = GetStartupCommand();
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath, writable: true)
            ?? throw new IOException("No se pudo abrir la configuración de inicio de Windows.");
        if (enabled)
            key.SetValue(ValueName, command, RegistryValueKind.String);
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    private static string GetStartupCommand()
    {
        string? executable = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executable)
            || !string.Equals(Path.GetFileName(executable), "Clippo.exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(executable))
        {
            throw new InvalidOperationException("Abre Clippo.exe para configurar el inicio con Windows.");
        }

        string fullPath = Path.GetFullPath(executable);
        if (fullPath.Contains('"'))
            throw new InvalidOperationException("La ruta de Clippo no es válida para el inicio de Windows.");

        return $"\"{fullPath}\" --startup";
    }
}
