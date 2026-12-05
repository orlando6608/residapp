-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* La corrección del servicio de un centro con un solo servicio (0126), con el horario por servicio: si nunca se cambió, pasa al inicial del servicio nuevo (0120); si se cambió, la fila se queda con
   sus valores y pasa al servicio nuevo. El resto, como en el 0126. */
CREATE   PROCEDURE dbo.corregir_servicio_centro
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

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;

    DECLARE @actual NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @actual = MAX(servicio_codigo) FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id;
    -- Solo un centro con un servicio; con varios se corrige unidad a unidad (corregir_tipo_unidad).
    IF @servicios <> 1
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF @actual = @servicio_codigo
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM dbo.residentes WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.familiares WITH (READCOMMITTEDLOCK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
    IF @servicio_codigo <> N'RESIDENCIA'
       AND EXISTS (SELECT 1 FROM dbo.habitaciones WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND estado = 'ACTIVE')
        THROW 51190, 'CENTER_SERVICE_TYPE_HAS_ROOMS', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @linea UNIQUEIDENTIFIER = NEWID();

    DECLARE @interruptor INT, @activa BIT;
    SELECT TOP (1) @interruptor = numero, @activa = activa FROM dbo.asistencia_centro WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id ORDER BY numero DESC;
    IF @servicio_codigo <> N'CENTRO_DE_DIA' AND @activa = 1
    BEGIN
        DECLARE @apagado UNIQUEIDENTIFIER = NEWID();
        INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (@apagado, @centro_id, @interruptor + 1, 0, 0, 0, @cuenta_id, N'PLATAFORMA', @ahora);
        INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'ATTENDANCE', @apagado, N'ATTENDANCE_CENTER_OFF', @ahora);
    END;

    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @actual,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @actual), 0) + 1,
            0, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);
    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1,
            1, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);

    -- La lista, con un solo UPDATE (nunca se queda vacía); después todas sus unidades, activas o no: primero su línea de constancia y después el tipo (lo comprueba TR_units_service_type_guard).
    UPDATE dbo.servicios_centro SET servicio_codigo = @servicio_codigo WHERE centro_id = @centro_id;
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), unit.centro_id, unit.id,
           ISNULL((SELECT MAX(h.numero) FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK) WHERE h.unidad_id = unit.id), 0) + 1,
           @servicio_codigo, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora
      FROM dbo.unidades unit WITH (UPDLOCK, FORCESEEK) WHERE unit.centro_id = @centro_id;
    UPDATE dbo.unidades SET tipo_de_servicio = @servicio_codigo WHERE centro_id = @centro_id;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE_TYPE', @linea, N'CENTER_SERVICE_TYPE_CHANGE', @ahora);

    -- El horario: nunca cambiado, pasa al inicial del servicio nuevo (0120); cambiado, la fila conserva sus valores y pasa al servicio nuevo.
    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro_historial WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id)
    BEGIN
        DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @centro_id;
        EXEC dbo.fijar_horario_inicial_centro @centro_id;
    END
    ELSE
        UPDATE dbo.comunicados_horario_centro SET servicio_codigo = @servicio_codigo WHERE centro_id = @centro_id AND servicio_codigo = @actual;

    COMMIT TRANSACTION;
END;
GO
