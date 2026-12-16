using Microsoft.Win32;

namespace QuotaPulse.Core.Autostart;

public sealed class RegistryRunAutostartManager
{
    public const string DefaultRunSubKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public const string DefaultValueName = "QuotaPulse";

    private readonly string _subKeyPath;
    private readonly string _valueName;

    public RegistryRunAutostartManager(
        string subKeyPath = DefaultRunSubKeyPath,
        string valueName = DefaultValueName)
    {
        _subKeyPath = subKeyPath;
        _valueName = valueName;
    }

    // Registro HKCU Run -> lee el comando configurado si existe -> string o null
    public string? GetRegisteredCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: false);
        return key?.GetValue(_valueName) as string;
    }

    // Registro HKCU Run -> verifica presencia de entrada activa -> booleano
    public bool IsEnabled() => !string.IsNullOrWhiteSpace(GetRegisteredCommand());

    // Ruta del ejecutable -> registra inicio automático en sesión de usuario sin UAC -> comando guardado
    public string Enable(string executablePath, string? arguments = "--resident")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        var fullPath = Path.GetFullPath(executablePath);
        var command = string.IsNullOrWhiteSpace(arguments)
            ? $"\"{fullPath}\""
            : $"\"{fullPath}\" {arguments.Trim()}";

        using var key = Registry.CurrentUser.CreateSubKey(_subKeyPath, writable: true)
            ?? throw new InvalidOperationException($"No se pudo abrir/crear HKCU\\{_subKeyPath}.");
        key.SetValue(_valueName, command, RegistryValueKind.String);
        return command;
    }

    // Solicitud de desactivación -> elimina únicamente el valor propio dejando HKCU limpio -> true si existía
    public bool Disable()
    {
        using var key = Registry.CurrentUser.OpenSubKey(_subKeyPath, writable: true);
        if (key is null || key.GetValue(_valueName) is null)
        {
            return false;
        }

        key.DeleteValue(_valueName, throwOnMissingValue: false);
        return true;
    }
}
