using System.Reflection;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>
/// Qué datos de la asistencia del Centro de Día llegan a sus pantallas (ADR 0019; lectura del DPO, 3.2, punto 4). No basta con que la vista no los pinte: la prueba fija por reflexión las propiedades de cada
/// modelo, de modo que añadir una obliga a cambiar esta prueba a propósito y a decidir qué perfiles la reciben. Qué valores van vacíos según el perfil lo comprueban las pruebas de integración.
/// </summary>
public class AttendanceViewDataTests
{
    public static TheoryData<Type, string[]> Models => new()
    {
        { typeof(AttendanceDayEntry), ["ResidentId", "ResidentName", "UnitId", "UnitName", "HasPattern", "Expected", "Mark", "ScheduledAbsence", "Status", "BeforeRecord"] },
        { typeof(AttendanceMark), ["Number", "State", "Cause", "Note"] },
        { typeof(AttendancePatternState), ["ResidentId", "ResidentName", "Number", "DaysMask", "Versions"] },
        { typeof(PatternVersionEntry), ["Number", "From", "DaysMask", "RegisteredOn", "RegisteredBy"] },
        { typeof(ScheduledAbsence), ["Id", "ResidentId", "ResidentName", "From", "To", "Reason", "Registered", "Shortened"] },
        { typeof(AbsenceEntry), ["On", "By"] },
        { typeof(AttendanceFollowUp), ["Absences", "Unmarked", "WithoutPattern"] },
        { typeof(FollowUpAbsence), ["ResidentId", "ResidentName", "UnitName", "Days", "Capped", "LastCame", "Since", "Causes"] },
        { typeof(FollowUpUnmarked), ["ResidentId", "ResidentName", "UnitName", "Days"] },
        { typeof(FollowUpWithoutPattern), ["ResidentId", "ResidentName", "UnitName"] },
    };

    [Theory]
    [MemberData(nameof(Models))]
    public void Cada_modelo_lleva_exactamente_los_datos_previstos_y_ninguno_la_cuenta_de_quien_lo_anoto(Type model, string[] expected)
    {
        var names = model.GetProperties().Select(p => p.Name).ToArray();

        Assert.Equal(expected.Order(), names.Order());
        // Ningún texto libre salvo los nombres de la persona y de la unidad y la nota; y ninguna cuenta.
        Assert.All(model.GetProperties().Where(p => p.PropertyType == typeof(string)), p => Assert.Contains(p.Name, (string[])["ResidentName", "UnitName", "Note"]));
        Assert.DoesNotContain(model.GetProperties(), p => p.PropertyType == typeof(AccountId));
    }

    [Fact]
    public void Todo_modelo_que_devuelve_la_asistencia_esta_en_esta_prueba()
    {
        // El estado del interruptor no lleva datos de personas.
        var pending = new Queue<Type>(typeof(IAttendanceStore).GetMethods().Select(m => m.ReturnType));
        var found = new HashSet<Type>();
        while (pending.TryDequeue(out var type))
        {
            foreach (var argument in type.GetGenericArguments())
            {
                pending.Enqueue(argument);
            }

            if (type.Assembly == typeof(IAttendanceStore).Assembly && !type.IsGenericType && type != typeof(AttendanceCenterState) && found.Add(type))
            {
                foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                {
                    pending.Enqueue(property.PropertyType);
                }
            }
        }

        Assert.Equal(Models.Select(row => ((Type)row[0]).Name).Order(), found.Select(type => type.Name).Order());
    }
}
