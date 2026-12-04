-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- 8. El servicio con el que nace un centro ---- */

CREATE PROCEDURE dbo.fijar_servicio_inicial_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16),
    @cuenta_id       UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @servicio_codigo IS NULL OR @servicio_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @servicio_codigo = CASE WHEN @servicio_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    -- Solo un centro sin servicio: los que ya existían tienen el suyo en la lista (y ninguna línea de constancia).
    IF EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;

    -- Primero la línea y después la lista, que la exige (TR_sc_reglas).
    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @servicio_codigo, 1, 1, N'ALTA_CENTRO', @cuenta_id, N'PLATAFORMA', SYSUTCDATETIME());
    INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centro_id, @servicio_codigo);

    COMMIT TRANSACTION;
END;
GO
