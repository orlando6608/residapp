using ResidApp.Application.Errors;

namespace ResidApp.Web.Models;

/// <summary>El aviso de un formulario de un episodio que no se ha podido guardar por un conflicto. Con el residente suspendido también es un
/// conflicto, pero el motivo es otro: recargar no lo arregla, hay que esperar a que Administración reanude su atención.</summary>
public static class FormConflictDisplay
{
    public static string Message(ApplicationFailure error, string changedMessage) =>
        error.Message == ApplicationResultRunner.ResidentSuspendedMessage || ApplicationResultRunner.IsEmergencyReturnFailure(error)
            ? error.Message + " Lo que has escrito sigue aquí para que puedas copiarlo."
            : changedMessage;
}
