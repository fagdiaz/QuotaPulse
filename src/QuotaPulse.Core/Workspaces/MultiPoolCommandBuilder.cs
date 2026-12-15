using QuotaPulse.Core.Quota;

namespace QuotaPulse.Core.Workspaces;

public enum AgentWorkloadKind
{
    ArchitectureAndSecurityAudit = 0,
    DiffReviewAndHardening,
    MechanicalScan,
    LocalOrchestration
}

public sealed record PoolRecommendation(
    string PoolLabel,
    string ModelId,
    string DisplayModel,
    string EffortLabel,
    string Rationale,
    string PowerShellCommand,
    string HandoffTemplate);

public static class MultiPoolCommandBuilder
{
    // Tipo de tarea y snapshot de cuota -> selecciona pool/modelo constitucional con fallback automático -> PoolRecommendation
    public static PoolRecommendation Recommend(
        AgentWorkloadKind workload,
        QuotaSnapshot? snapshot,
        string workspacePath,
        string handoffId)
    {
        var rawWorkspace = string.IsNullOrWhiteSpace(workspacePath) ? @"F:\08 - Desarrollo\QuotaPulse" : workspacePath.Trim();
        var rawHandoff = string.IsNullOrWhiteSpace(handoffId) ? $"GOB-{DateTime.Now:yyyyMMdd}-01" : handoffId.Trim();
        var safeWorkspace = rawWorkspace.Replace("'", "''");
        var safeHandoff = new string(rawHandoff.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
        if (string.IsNullOrWhiteSpace(safeHandoff))
        {
            safeHandoff = $"GOB-{DateTime.Now:yyyyMMdd}-01";
        }

        var claudeWeekly = snapshot?.ThirdPartyWeekly;
        var claude5h = snapshot?.ThirdPartyFiveHour;
        var poolCAvailable = claudeWeekly is not null && !claudeWeekly.Disabled && claudeWeekly.RemainingFraction > 0.05 &&
                             claude5h is not null && !claude5h.Disabled && claude5h.RemainingFraction > 0.10;

        string poolLabel;
        string modelId;
        string displayModel;
        string effort;
        string rationale;

        switch (workload)
        {
            case AgentWorkloadKind.ArchitectureAndSecurityAudit:
                if (poolCAvailable)
                {
                    poolLabel = "Pool C · Anthropic Read-Only (Cross-Family)";
                    modelId = "claude-opus-5-5-high";
                    displayModel = "Claude Opus 5.5";
                    effort = "Alto";
                    rationale = "Pool C disponible: independencia cross-family sin tocar cuota Gemini.";
                }
                else
                {
                    poolLabel = "Pool B Aislado · Gemini 4 (Fallback sin autorratificación)";
                    modelId = "gemini-4-carbon-high";
                    displayModel = "Gemini 4 Carbon";
                    effort = "Alto";
                    rationale = "Pool C en 0% o deshabilitado: enrutar auditoría a Carbon High en sesión CLI limpia.";
                }
                break;

            case AgentWorkloadKind.DiffReviewAndHardening:
                if (poolCAvailable)
                {
                    poolLabel = "Pool C · Anthropic Read-Only (Cross-Family R2)";
                    modelId = "claude-sonnet-5-5-high";
                    displayModel = "Claude Sonnet 5.5";
                    effort = "Alto";
                    rationale = "Pool C disponible: ideal para re-verificación R2 y pruebas adversariales.";
                }
                else
                {
                    poolLabel = "Pool B Aislado · Gemini 4 (Fallback R2)";
                    modelId = "gemini-4-carbon-high";
                    displayModel = "Gemini 4 Carbon";
                    effort = "Alto";
                    rationale = "Pool C sin cuota: ejecutar re-verificación independiente en sesión CLI aislada.";
                }
                break;

            case AgentWorkloadKind.MechanicalScan:
                poolLabel = "Pool B · Gemini 4 Escaneo Rápido";
                modelId = "gemini-4-hydrogen-medium";
                displayModel = "Gemini 4 Hydrogen";
                effort = "Medio";
                rationale = "Máxima eficiencia de cuota para inventarios, logs y escaneos read-only.";
                break;

            default:
                poolLabel = "Local AGY (Pool B) · Orquestador & Integrador Maestro";
                modelId = "gemini-4-neon-high";
                displayModel = "Gemini 4 Neon";
                effort = "Alto";
                rationale = "Único escritor en disco: integración, builds Release, speckit-stabilize y prompt.txt.";
                break;
        }

        var psCmd = workload == AgentWorkloadKind.LocalOrchestration
            ? $"Set-Location -LiteralPath '{safeWorkspace}'; agy --model {modelId}"
            : $"Set-Location -LiteralPath '{safeWorkspace}'; $p = Get-Content -Raw 'scratch\\{safeHandoff}_prompt.md'; agy --model {modelId} --mode plan --sandbox --disable-slash-commands --settings '{{\\\"useG1Credits\\\":false}}' --print-timeout 120s --print $p | Tee-Object -FilePath 'scratch\\{safeHandoff}_verdict.md'";

        var handoff = $"""
            # Handoff {safeHandoff} (Read-Only)
            - **Workspace:** `{safeWorkspace}`
            - **Pool / Modelo:** `{poolLabel}` · `{displayModel} ({effort})`
            - **Objetivo acotado:** Auditar cambios recientes en modo read-only y devolver dictamen `RATIFICADO | REQUIERE AJUSTE | BLOQUEADO` con hallazgos `P0/P1/P2` por archivo y línea.
            """;

        return new PoolRecommendation(poolLabel, modelId, displayModel, effort, rationale, psCmd, handoff);
    }
}
