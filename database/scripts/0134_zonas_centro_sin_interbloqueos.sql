/*
 * 0134 — Cambiar la zona horaria de un centro deja de interbloquearse (error 1205) con el mismo cambio en otro centro.
 *
 * TR_zc_valid (0109) buscaba la fila anterior del centro sin usar un índice: con pocas filas, SQL Server recorría la tabla entera y esperaba a la fila que otro centro acababa de insertar, que a
 * su vez esperaba a la suya. Se cancelaba uno de los dos cambios, sin dejar datos a medias. Falló en la CI (ZonaHorariaCentroTests) y, en bases locales recién creadas, siempre que se probó con
 * varios centros a la vez (Cambiar_la_zona_de_varios_centros_a_la_vez_no_se_estorba).
 *
 * Ahora la busca por el centro y el número (FORCESEEK), como en el 0118, el 0131 y el 0133.
 *
 * Las reglas, los códigos de error y los permisos no cambian. Sin tablas, columnas, índices ni datos nuevos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

/* El centro reservado de Plataforma usa siempre Madrid y no tiene fila; cada fila sigue a la anterior y una corrección cambia de verdad de zona. */
ALTER TRIGGER dbo.TR_zc_valid ON dbo.zonas_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50992, 'CENTER_TIMEZONE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.zonas_centro previous WITH (FORCESEEK (UX_zc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.zona_codigo = i.zona_codigo))
        THROW 50993, 'CENTER_TIMEZONE_SEQUENCE_INVALID', 1;
END;
GO

COMMIT TRANSACTION;
GO
