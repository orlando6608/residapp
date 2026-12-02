namespace ResidApp.Web.Security;

/// <summary>
/// Lo que no se ha podido leer del centro en esta petición (fallos de lectura; decisiones de Orlando, 2026-11-29). Sin la zona horaria las horas salen en la de la península: las pantallas lo dicen
/// y no se guarda ninguna hora que dependa de ella. El «hoy» y el «ahora» que calcula el servidor (el límite de «hoy» al dar de baja o al cambiar citas y turnos, el «vencido» de un
/// seguimiento) también salen en los de la península y no bloquean nada (decisión de Orlando, 2026-12-02): solo difieren en un centro de Canarias, en una hora, y el aviso rojo ya dice
/// que las horas pueden no ser las del centro. Sin el tipo de servicio las pantallas salen como las de una Residencia: lo dicen, y las que solo existen en un tipo de centro ni se abren ni
/// guardan. Lo marcan <see cref="CenterTimeMiddleware"/> y <see cref="CenterServiceTypeMiddleware"/>; lo pintan las plantillas de página.
/// </summary>
public static class UnreadCenterData
{
    public const string ZoneNotice =
        "No se ha podido comprobar la hora de tu centro: las horas pueden no ser las del centro y algunas no se pueden guardar ahora. Vuelve a intentarlo.";
    public const string TimeNotSaved = "No se ha podido comprobar la hora de tu centro, así que no se ha guardado. Vuelve a intentarlo.";
    public const string TypeNotice =
        "No se ha podido comprobar si tu centro es una Residencia o un Centro de Día: pueden salir o faltar opciones. Vuelve a intentarlo.";
    public const string TypeBlocked = "No se ha podido comprobar el tipo de tu centro, así que esta pantalla no se abre ni guarda nada. Vuelve a intentarlo.";

    private static readonly object Zone = new();
    private static readonly object Type = new();

    public static void MarkZone(HttpContext context) => context.Items[Zone] = true;

    public static void MarkType(HttpContext context) => context.Items[Type] = true;

    public static bool ZoneUnread(HttpContext context) => context.Items.ContainsKey(Zone);

    public static bool TypeUnread(HttpContext context) => context.Items.ContainsKey(Type);
}
