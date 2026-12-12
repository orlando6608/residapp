/*
 * 0131 — Dos correcciones del 0130.
 *
 * Las reglas de la restricción de entrega (TR_rre_reglas y TR_rrn_reglas) dejan de provocar interbloqueos (error 1205) entre altas o bajas de personas distintas, también de
 * centros distintos.
 *
 * El nombre repetido se buscaba por centro y residente en restriccion_entrega_nombre, que no tenía índice para eso, y «¿ya está retirada?» no buscaba en el índice de las BAJA: los disparadores
 * recorrían la tabla, tropezaban con filas de otra inserción sin confirmar y las dos se esperaban la una a la otra. Como leen con READCOMMITTEDLOCK, también ocurre con READ_COMMITTED_SNAPSHOT
 * (Azure). Ahora buscan (FORCESEEK) y solo tocan las filas de esa persona, como en el 0118. En la prueba local fallaban 7 de 8 altas a la vez.
 *
 * Además, el procedimiento suprimir_nombre_restriccion escribía la línea de auditoría sin unidad, así que la veía cualquier Administración del centro, también la que no tiene la unidad de la persona,
 * con su nombre. Ahora guarda la unidad donde está (o la última que tuvo).
 *
 * Las reglas y los códigos de error no cambian. Un índice nuevo, sin el nombre (consulta previa a dpo-residapp, 2026-12-12). Sin tablas, columnas, datos ni permisos nuevos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE INDEX IX_rrn_residente ON dbo.restriccion_entrega_nombre (centro_id, residente_id);
GO

-- La restricción (parte estructural). Una ALTA exige un centro con el servicio de Centro de Día, una persona activa y no suspendida que esté AHORA en una unidad de día, y deja como máximo 5 ALTA
-- vigentes por persona (valor propuesto, sin validar por CJ). Una BAJA remite a una ALTA del mismo centro y persona, todavía sin BAJA; retirar una restricción es reducir datos y no exige nada
-- más (ni que la persona siga en la unidad de día ni que la función esté encendida: la aplicación lo decide).
ALTER TRIGGER dbo.TR_rre_reglas ON dbo.restriccion_entrega AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'ALTA'
           AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.tipo_codigo = N'ALTA'
           AND (r.estado <> N'ACTIVE'
                OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)))
        THROW 51218, 'REGRESO_RESIDENT_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE i.tipo_codigo = N'ALTA' AND NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51219, 'REGRESO_NOT_IN_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.restriccion_entrega alta WITH (READCOMMITTEDLOCK) ON alta.id = i.restriccion_id AND alta.tipo_codigo = N'ALTA'
                                                                         AND alta.centro_id = i.centro_id AND alta.residente_id = i.residente_id
         WHERE i.tipo_codigo = N'BAJA' AND alta.id IS NULL)
        THROW 51221, 'REGRESO_RESTRICTION_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'ALTA'
           AND (SELECT COUNT(*) FROM dbo.restriccion_entrega a WITH (READCOMMITTEDLOCK, FORCESEEK (IX_rre_residente (centro_id, residente_id)))
                 WHERE a.centro_id = i.centro_id AND a.residente_id = i.residente_id AND a.tipo_codigo = N'ALTA'
                   AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega b WITH (READCOMMITTEDLOCK, FORCESEEK (UX_rre_baja (restriccion_id))) WHERE b.restriccion_id = a.id AND b.tipo_codigo = N'BAJA')) > 5)
        THROW 51222, 'REGRESO_RESTRICTION_LIMIT', 1;
END;
GO

-- El nombre: remite a una ALTA del mismo centro y persona, y no repite el de otra ALTA vigente de esa persona (sin distinguir mayúsculas ni acentos).
ALTER TRIGGER dbo.TR_rrn_reglas ON dbo.restriccion_entrega_nombre AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.restriccion_entrega alta WITH (READCOMMITTEDLOCK) ON alta.id = i.restriccion_id AND alta.tipo_codigo = N'ALTA'
                                                                         AND alta.centro_id = i.centro_id AND alta.residente_id = i.residente_id
         WHERE alta.id IS NULL)
        THROW 51221, 'REGRESO_RESTRICTION_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.restriccion_entrega_nombre other WITH (READCOMMITTEDLOCK, FORCESEEK (IX_rrn_residente (centro_id, residente_id))) ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.restriccion_id <> i.restriccion_id
         WHERE other.nombre COLLATE Latin1_General_100_CI_AI = i.nombre COLLATE Latin1_General_100_CI_AI
           AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega baja WITH (READCOMMITTEDLOCK, FORCESEEK (UX_rre_baja (restriccion_id))) WHERE baja.restriccion_id = other.restriccion_id AND baja.tipo_codigo = N'BAJA'))
        THROW 51223, 'REGRESO_NAME_DUPLICATE', 1;
END;
GO

/* ---- Suprimir el nombre de un tercero: lo único que puede borrar una fila de restriccion_entrega_nombre. Como en el 0130, y desde el 0131 su línea de auditoría lleva la unidad. ---- */

ALTER PROCEDURE dbo.suprimir_nombre_restriccion
    @centro_id      UNIQUEIDENTIFIER,
    @restriccion_id UNIQUEIDENTIFIER,
    @cuenta_id      UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    -- Solo la Administración de ese centro, con la sesión de la persona que lo pide.
    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'ADMINISTRACION' AND ambito.centro_id = @centro_id)
        THROW 51224, 'REGRESO_ERASE_FORBIDDEN', 1;

    BEGIN TRANSACTION;

    DECLARE @residente_id UNIQUEIDENTIFIER;
    SELECT @residente_id = residente_id FROM dbo.restriccion_entrega_nombre WITH (UPDLOCK, HOLDLOCK) WHERE restriccion_id = @restriccion_id AND centro_id = @centro_id;
    IF @residente_id IS NULL
        THROW 51221, 'REGRESO_RESTRICTION_INVALID', 1;

    DELETE FROM dbo.restriccion_entrega_nombre WHERE restriccion_id = @restriccion_id AND centro_id = @centro_id;

    -- Constancia solo con identificadores: quién, cuándo y de qué fila; nunca el nombre.
    -- La unidad donde está la persona o, si está de baja, la última que tuvo: la Auditoría limita cada línea a las Administraciones que tienen su unidad, y sin unidad la verían todas (0131).
    DECLARE @unidad_id UNIQUEIDENTIFIER = (SELECT TOP (1) location.unidad_id FROM dbo.intervalos_ubicacion_residente location WITH (READCOMMITTEDLOCK, INDEX (IX_rli_residente))
                                            WHERE location.centro_id = @centro_id AND location.residente_id = @residente_id ORDER BY location.vigente_desde DESC);

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'ADMINISTRACION', @centro_id, @unidad_id, @residente_id, N'DELIVERY_RESTRICTION', @restriccion_id, N'DELIVERY_RESTRICTION_ERASE', SYSUTCDATETIME());

    COMMIT TRANSACTION;
END;
GO

COMMIT TRANSACTION;
GO
