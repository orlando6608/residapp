using System.ComponentModel.DataAnnotations;
using ResidApp.Shared;

namespace ResidApp.Domain.Enfermeria;

/// <summary>Por qué cerró el sistema un evento, sin que lo cerrara una persona (dbo.eventos_asistenciales.cierre_sistema_codigo): al dar de baja al residente
/// por fallecimiento (script 0042) o al suspender su atención por un ingreso hospitalario (script 0142). El autor guardado es la cuenta de Administración que lo
/// hizo, así que nunca se atribuye a Enfermería ni a Medicina. Los otros dos códigos de esa columna no están aquí: el cierre excepcional lo hace Dirección
/// Clínica y el cierre por baja, Enfermería o Medicina, y su perfil consta en la auditoría del cierre.</summary>
public enum SystemClosureReason
{
    [Code("FALLECIMIENTO")] Fallecimiento,
    [Code("SUSPENSION")] Suspension,
}

/// <summary>De dónde procede un evento asistencial (dbo.eventos_asistenciales.origen_codigo). Cada origen
/// conserva su autoría real: un evento propio de Enfermería nunca aparenta venir de Auxiliar (ENF-16), ni uno
/// propio de Medicina de un escalado (MED-18).</summary>
public enum ClinicalEventOrigin
{
    [Code("CAMBIO_AUXILIAR")] [Display(Name = "Cambio registrado por Auxiliar")] CambioAuxiliar,
    [Code("EVENTO_ENFERMERIA")] [Display(Name = "Evento observado por Enfermería")] EventoEnfermeria,
    [Code("EVENTO_MEDICINA")] [Display(Name = "Evento observado por Medicina")] EventoMedicina,
}

/// <summary>Estados del evento (docs/flujos-clinicos/valoracion-escalado-enfermeria.md, "Estados del
/// evento"). Solo los que existen hoy; el protocolo urgente llegará con la historia 6 de la decisión
/// asistencial, y los estados propios de Medicina con su vertical.</summary>
public enum ClinicalEventStatus
{
    [Code("PENDIENTE")] [Display(Name = "Pendiente")] Pendiente,
    [Code("EN_VALORACION")] [Display(Name = "En valoración")] EnValoracion,
    [Code("EN_SEGUIMIENTO")] [Display(Name = "En seguimiento")] EnSeguimiento,
    [Code("ESCALADO_MEDICINA")] [Display(Name = "Escalado a Medicina")] EscaladoMedicina,
    [Code("EN_VALORACION_MEDICA")] [Display(Name = "En valoración médica")] EnValoracionMedica,
    [Code("CON_INDICACION_PENDIENTE")] [Display(Name = "Con indicación pendiente")] ConIndicacionPendiente,
    [Code("EN_SEGUIMIENTO_MEDICO")] [Display(Name = "En seguimiento médico")] EnSeguimientoMedico,
    [Code("PROTOCOLO_URGENTE")] [Display(Name = "Protocolo urgente activo")] ProtocoloUrgente,
    [Code("PROTOCOLO_URGENTE_MEDICO")] [Display(Name = "Protocolo urgente activo (Medicina)")] ProtocoloUrgenteMedico,
    [Code("CERRADO")] [Display(Name = "Cerrado")] Cerrado,
}
