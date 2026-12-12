-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- Suprimir el nombre de un tercero: lo único que puede borrar una fila de restriccion_entrega_nombre. Como en el 0130, y desde el 0131 su línea de auditoría lleva la unidad. ---- */

CREATE PROCEDURE dbo.suprimir_nombre_restriccion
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
