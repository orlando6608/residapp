-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.quitar_servicio_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16),
    @canal_codigo    NVARCHAR(16),
    @recibida_en     DATETIME2(3),
    @cuenta_id       UNIQUEIDENTIFIER,
    @referencia      NVARCHAR(40) OUTPUT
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
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Los espacios finales no cuentan al comparar: sin la comprobación de longitud, «OTRO » se guardaría con su espacio.
    IF @canal_codigo IS NULL OR @canal_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO') OR DATALENGTH(@canal_codigo) <> 2 * LEN(@canal_codigo)
       OR @recibida_en IS NULL OR @recibida_en > @ahora
        THROW 51204, 'CENTER_SERVICE_REQUEST_INVALID', 1;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    DECLARE @servicios INT, @tiene BIT;
    SELECT @servicios = COUNT(*), @tiene = MAX(CASE WHEN servicio_codigo = @servicio_codigo THEN 1 ELSE 0 END)
      FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id;
    IF ISNULL(@tiene, 0) = 0
        THROW 51201, 'CENTER_SERVICE_ABSENT', 1;
    IF @servicios = 1
        THROW 51202, 'CENTER_SERVICE_LAST', 1;
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id))) WHERE centro_id = @centro_id AND estado = 'ACTIVE' AND tipo_de_servicio = @servicio_codigo)
        THROW 51203, 'CENTER_SERVICE_HAS_UNITS', 1;

    DECLARE @linea UNIQUEIDENTIFIER = NEWID(), @numero INT =
        ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1;
    SET @referencia = CONCAT(@servicio_codigo, N'-', FORMAT(@numero, 'D4'));

    INSERT INTO dbo.servicios_centro_constancia
        (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo, @numero, 0, N'PETICION_CENTRO', @referencia, @canal_codigo, @recibida_en, @cuenta_id, N'PLATAFORMA', @ahora);
    -- Su horario se conserva, por si vuelve (ADR 0020, punto 18).
    DELETE FROM dbo.servicios_centro WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE', @linea, N'CENTER_SERVICE_REMOVE', @ahora);

    COMMIT TRANSACTION;
END;
GO
