using System.Globalization;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Shared;
using ResidApp.Web.Security;

namespace ResidApp.Web.Models;

/// <summary>Una línea de «Requiere atención» de «Centros». Sin centro, es de las cuentas de varios centros.</summary>
public sealed record PlatformAttentionLine(CenterId? CenterId, string? CenterName, string Text, bool ResolvedInAccounts = false);

/// <summary>Lo que requiere atención en «Centros». Con <see cref="Centers"/> o <see cref="Invitations"/> null no se ha podido leer: no se puede decir que no haya nada.
/// Los módulos que vencen tienen su propio bloque debajo; aquí solo se sabe si hay alguno o si no se han podido comprobar.</summary>
public sealed record PlatformAttentionViewModel(
    IReadOnlyList<PlatformCenterFigures>? Centers, PlatformInvitations? Invitations, bool ModulesPending, bool ModulesUnread)
{
    public bool Unread => Centers is null || Invitations is null;

    /// <summary>De más a menos urgente, en un orden fijo; dentro de cada aviso, por nombre de centro. Solo centros activos.</summary>
    public IReadOnlyList<PlatformAttentionLine> Lines
    {
        get
        {
            var lines = new List<PlatformAttentionLine>();
            var active = Centers?.Where(c => c.Active).ToList() ?? [];

            // 1. Invitaciones caducadas que Plataforma puede volver a crear.
            foreach (var center in active)
            {
                if (Invitations?.Centers.FirstOrDefault(i => i.CenterId == center.CenterId) is { ExpiredAdministration: > 0 and var expired })
                {
                    lines.Add(Of(center, expired == 1
                        ? "1 invitación de Administración caducada sin usar."
                        : $"{expired} invitaciones de Administración caducadas sin usar."));
                }
            }

            if (Invitations is { ExpiredSeveralCenters: > 0 and var several })
            {
                lines.Add(new(null, null, several == 1
                    ? "1 cuenta de varios centros con la invitación caducada sin usar."
                    : $"{several} cuentas de varios centros con la invitación caducada sin usar."));
            }

            // 2. Centros a los que nadie de Administración puede entrar.
            lines.AddRange(active.Where(c => !c.AdministrationCanEnter)
                .Select(c => Of(c, "Ninguna cuenta de Administración puede entrar (alta sin terminar o suspendida).")
                    with { ResolvedInAccounts = c.AdministrationOnlyShared }));

            // 3. Con varios servicios solo Plataforma crea unidades (ADR 0020, punto 4): un servicio sin ninguna activa es cosa suya.
            foreach (var center in active.Where(c => c.Services.Count > 1))
            {
                lines.AddRange(center.Services
                    .Where(service => !center.Units.Any(u => u.Type == service && u.Active && u.Units > 0))
                    .Select(service => Of(center, $"Ofrece {CenterServiceTypeDisplay.Label(service)} y no tiene ninguna unidad activa de ese servicio.")));
            }

            // 4. Unidades que nadie tiene.
            foreach (var center in active.Where(c => c.UnitsWithoutAdministration.Count > 0))
            {
                var names = string.Join(", ", center.UnitsWithoutAdministration.Select(name => $"«{name}»"));
                lines.Add(Of(center, center.UnitsWithoutAdministration.Count == 1
                    ? $"Ninguna Administración tiene asignada la unidad {names}."
                    : $"Ninguna Administración tiene asignadas las unidades {names}."));
            }

            return lines;
        }
    }

    private static PlatformAttentionLine Of(PlatformCenterFigures center, string text) => new(center.CenterId, center.Name, text);
}

/// <summary>El panel de Plataforma «Servicio». Un bloque null no se pudo leer. <paramref name="Period"/> es solo el de los accesos; lo demás es de ahora.</summary>
public sealed record PlatformPanelViewModel(
    DateTime GeneratedAt, DateTimeOffset Now, IReadOnlyList<PlatformCenterFigures>? Centers, PlatformAccounts? Accounts, PlatformInvitations? Invitations,
    DashboardPeriod Period, IReadOnlyList<PlatformAccessCount>? Access);

/// <summary>Cómo se escribe el panel de Plataforma: las cifras, las celdas de la tabla de centros y el gráfico de cuentas.</summary>
public static class PlatformPanelDisplay
{
    public const int NewCenterDays = 30;

    /// <summary>Los periodos de los accesos: no hay 12 meses para que el gráfico no condicione cuánto se guarda el registro (dashboards-lectura-dpo.md).</summary>
    public static readonly IReadOnlyList<DashboardRange> AccessRanges = [DashboardRange.SieteDias, DashboardRange.TreintaDias];

    public static DashboardRange Range(string? code) => code == "30d" ? DashboardRange.TreintaDias : DashboardRange.SieteDias;

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private static readonly SystemProfile[] StaffProfiles =
    [
        SystemProfile.Administracion, SystemProfile.DireccionClinica, SystemProfile.Medicina, SystemProfile.Enfermeria, SystemProfile.Auxiliar,
    ];

    private static string Plural(int count, string one, string many) => count == 1 ? one : many;

    private static string Number(int value) => value.ToString(Spanish);

    /// <summary>«Solo Residencia», «Solo Centro de Día» o «Residencia y Centro de Día».</summary>
    public static string ServiceGroup(IReadOnlyList<CenterServiceType> services) => services.Count switch
    {
        0 => "Sin servicio anotado",
        1 => "Solo " + CenterServiceTypeDisplay.Label(services[0]),
        _ => CenterServiceTypeDisplay.LabelOfServices(services),
    };

    /// <summary>Cuántos centros hay de cada combinación de servicios; suman el total. Las de un servicio y la de todos salen aunque estén a cero.</summary>
    public static IReadOnlyList<(string Group, int Centers)> ServiceGroups(IReadOnlyList<PlatformCenterFigures> centers) =>
        Enum.GetValues<CenterServiceType>().Select(type => ServiceGroup([type]))
            .Append(ServiceGroup(Enum.GetValues<CenterServiceType>()))
            .Concat(centers.Select(c => ServiceGroup(c.Services)))
            .Distinct()
            .Select(group => (group, centers.Count(c => ServiceGroup(c.Services) == group)))
            .ToList();

    /// <summary>«2 de Residencia · 1 de Centro de Día», solo las activas.</summary>
    public static string ActiveUnits(PlatformCenterFigures center)
    {
        var parts = Enum.GetValues<CenterServiceType>()
            .Select(type => (type, count: center.Units.Where(u => u.Type == type && u.Active).Sum(u => u.Units)))
            .Where(part => part.count > 0)
            .Select(part => $"{part.count} de {CenterServiceTypeDisplay.Label(part.type)}")
            .ToList();
        return parts.Count == 0 ? "Ninguna" : string.Join(" · ", parts);
    }

    public static string Accounts(PlatformAccounts accounts, CenterId center)
    {
        var row = accounts.Centers.FirstOrDefault(c => c.CenterId == center);
        var active = row?.Active ?? 0;
        var suspended = row?.Suspended ?? 0;
        var withoutUnits = row?.WithoutUnits ?? 0;
        return $"{active} {Plural(active, "activa", "activas")} · {suspended} {Plural(suspended, "suspendida", "suspendidas")} · {withoutUnits} sin unidades";
    }

    public static string Invitations(PlatformInvitations invitations, CenterId center)
    {
        var row = invitations.Centers.FirstOrDefault(c => c.CenterId == center);
        var open = (row?.Pending ?? 0) + (row?.Expired ?? 0);
        var expired = row?.Expired ?? 0;
        return expired == 0 ? Number(open) : $"{open} ({expired} {Plural(expired, "caducada", "caducadas")})";
    }

    /// <summary>«1 de 3»: cuántas cuentas de personal del centro tienen passkey.</summary>
    public static string Passkeys(PlatformAccounts accounts, CenterId center)
    {
        var row = accounts.Centers.FirstOrDefault(c => c.CenterId == center);
        return $"{row?.WithPasskey ?? 0} de {(row?.Active ?? 0) + (row?.Suspended ?? 0) + (row?.WithoutUnits ?? 0)}";
    }

    public static IReadOnlyList<StatCard> Cards(PlatformPanelViewModel model) =>
    [
        CentersCard(model), ActivityCard(model), UnitsCard(model), AccountsCard(model), SeveralCentersCard(model), InvitationsCard(model),
        LockedCard(model), PasskeysCard(model),
    ];

    private static StatCard CentersCard(PlatformPanelViewModel model)
    {
        const string title = "Centros";
        return model.Centers is not { } centers ? StatCard.Missing(title)
            : new(title, Number(centers.Count), Plural(centers.Count, "centro dado de alta", "centros dados de alta"),
                ServiceGroups(centers).Select(g => $"{g.Group}: {g.Centers}").ToList());
    }

    private static StatCard ActivityCard(PlatformPanelViewModel model)
    {
        const string title = "Centros activos";
        if (model.Centers is not { } centers)
        {
            return StatCard.Missing(title);
        }

        var active = centers.Count(c => c.Active);
        var recent = centers.Count(c => c.CreatedAt >= model.Now.AddDays(-NewCenterDays));
        return new(title, Number(active), Plural(active, "centro activo", "centros activos"),
            [$"Inactivos: {centers.Count - active}", $"Dados de alta en los últimos {NewCenterDays} días: {recent}"]);
    }

    private static StatCard UnitsCard(PlatformPanelViewModel model)
    {
        const string title = "Unidades activas";
        if (model.Centers is not { } centers)
        {
            return StatCard.Missing(title);
        }

        var units = centers.SelectMany(c => c.Units).ToList();
        var active = units.Where(u => u.Active).Sum(u => u.Units);
        var details = Enum.GetValues<CenterServiceType>()
            .Select(type => $"De {CenterServiceTypeDisplay.Label(type)}: {units.Where(u => u.Type == type && u.Active).Sum(u => u.Units)}")
            .Append($"Inactivas, aparte: {units.Where(u => !u.Active).Sum(u => u.Units)}")
            .ToList();
        return new(title, Number(active), Plural(active, "unidad", "unidades"), details);
    }

    private static StatCard AccountsCard(PlatformPanelViewModel model)
    {
        const string title = "Cuentas de personal";
        return model.Accounts is not { } accounts ? StatCard.Missing(title)
            : new(title, Number(accounts.Total), Plural(accounts.Total, "cuenta, sin contar Familia", "cuentas, sin contar Familia"),
                [$"Suspendidas: {accounts.Suspended}"]);
    }

    private static StatCard SeveralCentersCard(PlatformPanelViewModel model)
    {
        const string title = "Cuentas en varios centros";
        return model.Accounts is not { } accounts ? StatCard.Missing(title)
            : new(title, Number(accounts.InSeveralCenters), Plural(accounts.InSeveralCenters, "cuenta de personal", "cuentas de personal"), []);
    }

    private static StatCard InvitationsCard(PlatformPanelViewModel model)
    {
        const string title = "Invitaciones sin usar";
        if (model.Invitations is not { } invitations)
        {
            return StatCard.Missing(title);
        }

        var open = invitations.Pending + invitations.Expired;
        return new(title, Number(open), Plural(open, "invitación de personal", "invitaciones de personal"),
            [$"Todavía válidas: {invitations.Pending}", $"Caducadas: {invitations.Expired}"]);
    }

    private static StatCard LockedCard(PlatformPanelViewModel model)
    {
        const string title = "Cuentas bloqueadas ahora";
        return model.Accounts is not { } accounts ? StatCard.Missing(title)
            : new(title, Number(accounts.Locked), Plural(accounts.Locked, "cuenta de personal", "cuentas de personal"),
                [$"Se bloquean {AccesoOptions.DuracionBloqueo.TotalMinutes:0} minutos tras {AccesoOptions.IntentosAntesDeBloquear} intentos fallidos y se desbloquean solas"]);
    }

    private static StatCard PasskeysCard(PlatformPanelViewModel model)
    {
        const string title = "Cuentas con passkey";
        return model.Accounts is not { } accounts ? StatCard.Missing(title)
            : new(title, Number(accounts.WithPasskey), Plural(accounts.WithPasskey, "cuenta de personal", "cuentas de personal"),
                [$"De {accounts.Total} {Plural(accounts.Total, "cuenta", "cuentas")} de personal"]);
    }

    /// <summary>Entradas correctas e intentos fallidos por día (7 días) o por semana (30 días), con los mismos tramos que el panel de Administración.</summary>
    public static BarChart Accesses(DashboardPeriod period, IReadOnlyList<PlatformAccessCount> counts)
    {
        string[] series = ["Entradas correctas", "Intentos fallidos"];
        var rows = new List<ChartRow>();
        var table = new List<ChartTableRow>();
        foreach (var bucket in period.Buckets)
        {
            var inBucket = counts.Where(c => c.Day >= bucket.From && c.Day <= bucket.To).ToList();
            var entries = inBucket.Where(c => PlatformAccessTypes.Entries.Contains(c.Type)).Sum(c => c.Count);
            var failures = inBucket.Where(c => PlatformAccessTypes.Failures.Contains(c.Type)).Sum(c => c.Count);
            var label = AdministrationPanelDisplay.BucketLabel(period.Range, bucket);
            rows.Add(new(label, [entries, failures], $"Entradas {entries} · Fallidos {failures}"));
            table.Add(new(label, [Number(entries), Number(failures)]));
        }

        return new(series, false, rows, new("Entradas e intentos fallidos", AdministrationPanelDisplay.BucketHeader(period.Range), series, table));
    }

    /// <summary>Una barra por centro, siempre en orden de nombre; la tabla añade cuántas cuentas hay de cada perfil.</summary>
    public static BarChart AccountsByCenter(IReadOnlyList<PlatformCenterFigures> centers, PlatformAccounts accounts)
    {
        var byCenter = accounts.Centers.ToDictionary(c => c.CenterId);
        var rows = new List<ChartRow>();
        var table = new List<ChartTableRow>();
        foreach (var center in centers)
        {
            var row = byCenter.GetValueOrDefault(center.CenterId);
            int[] values = [row?.Active ?? 0, row?.Suspended ?? 0, row?.WithoutUnits ?? 0];
            rows.Add(new(center.Name, values, Accounts(accounts, center.CenterId)));
            table.Add(new(center.Name, [.. values.Select(Number), .. StaffProfiles.Select(p => Number(row?.ByProfile.GetValueOrDefault(p) ?? 0))]));
        }

        return new(["Activas", "Suspendidas", "Sin unidades"], true, rows,
            new("Cuentas de personal por centro", "Centro",
                ["Activas", "Suspendidas", "Sin unidades", .. StaffProfiles.Select(SystemProfileDisplay.Label)], table));
    }
}
