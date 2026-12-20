using System.ComponentModel.DataAnnotations;
using ResidApp.Application.Ports;
using ResidApp.Domain.Residents;

namespace ResidApp.Web.Models;

/// <summary>Las bajas que esperan, en el Inicio de Enfermería o de Medicina (script 0139). Items null: no se han podido leer.</summary>
public sealed record AvisosBajaModel(IReadOnlyList<DischargeNoticeItem>? Items, string Controller);

/// <summary>La baja que espera de un residente con los episodios que este perfil puede cerrar. Waiting null: no se ha podido leer. DetailAction es la pantalla
/// del episodio en el controlador en curso (DetalleCambio en Enfermería, Escalado en Medicina).</summary>
public sealed record BajaEsperandoViewModel(DischargeWaiting? Waiting, string DetailAction);

/// <summary>Cierre por baja: el motivo, obligatorio y corto (dpo-residapp, 2026-12-20), más la decisión de comunicación a la familia de cualquier cierre.</summary>
public sealed class CerrarPorBajaFormModel : CerrarFormModel
{
    [Required(ErrorMessage = "Escribe el motivo del cierre por baja.")]
    [StringLength(DischargeNotice.MaxClosureReasonLength, ErrorMessage = "El motivo del cierre por baja tiene que tener 300 caracteres como mucho.")]
    [Display(Name = "Motivo del cierre por baja")]
    public string? Motivo { get; set; }

    public static new CerrarPorBajaFormModel For(PendingChangeDetail detail) =>
        new() { EventoId = detail.EventId, Revision = detail.Revision, OperacionId = Guid.NewGuid() };
}

/// <summary>El episodio, la baja que espera y el formulario. Waiting null con WaitingUnread: al volver a mostrar el formulario tras un error no se ha podido
/// comprobar el aviso (al cerrar se vuelve a comprobar); null sin WaitingUnread: ya no hay aviso vigente y no se ofrece cerrar.</summary>
public sealed record CerrarPorBajaViewModel(
    PendingChangeDetail Event, DischargeWaiting? Waiting, CerrarPorBajaFormModel Form, string DetailAction, bool WaitingUnread = false);
