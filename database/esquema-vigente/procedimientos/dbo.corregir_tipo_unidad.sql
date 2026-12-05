-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- 9. Corregir el tipo de una unidad que nunca ha tenido personas (ADR 0020, punto 6) ---- */

/* Solo en un centro con más de un servicio (con uno, se corrige el centro entero) y a otro servicio vigente. Bloquea el centro y después la unidad por UX_units_center_id, la misma fila del índice
   que comprueba la clave ajena de cualquier tabla que la nombre: un alta, un traslado o un episodio que entren a la vez en ella esperan, y después ven el tipo nuevo. Las habitaciones se comprueban
   antes que las personas, para que su código no diga que no hay nadie (condición 6.7.2 del DPO); cualquier rastro de una persona da el mismo código, sin decir cuál. */
CREATE PROCEDURE dbo.corregir_tipo_unidad
    @centro_id   UNIQUEIDENTIFIER,
    @unidad_id   UNIQUEIDENTIFIER,
    @tipo_codigo NVARCHAR(16),
    @cuenta_id   UNIQUEIDENTIFIER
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
    IF @tipo_codigo IS NULL OR @tipo_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @tipo_codigo = CASE WHEN @tipo_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF (SELECT COUNT(*) FROM dbo.servicios_centro WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id) < 2
        THROW 51213, 'UNIT_SERVICE_TYPE_SINGLE_SERVICE', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo_codigo)
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;

    DECLARE @actual NVARCHAR(16);
    SELECT @actual = tipo_de_servicio FROM dbo.unidades WITH (XLOCK, ROWLOCK, INDEX (UX_units_center_id)) WHERE centro_id = @centro_id AND id = @unidad_id;
    IF @actual IS NULL
        THROW 51212, 'UNIT_SERVICE_TYPE_UNIT_INVALID', 1;
    IF @actual = @tipo_codigo
        THROW 51214, 'UNIT_SERVICE_TYPE_UNCHANGED', 1;
    IF @tipo_codigo <> N'RESIDENCIA'
       AND EXISTS (SELECT 1 FROM dbo.habitaciones WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND unidad_id = @unidad_id AND estado = 'ACTIVE')
        THROW 51207, 'UNIT_SERVICE_TYPE_HAS_ROOMS', 1;
    -- Cualquier rastro de una persona (la lista la vigila UnidadRastrosTests, que falla si aparece otra tabla con unidad sin clasificar).
    IF EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.bajas_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.basales_borrador WHERE centro_id = @centro_id AND creado_en_unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.basales_version WHERE centro_id = @centro_id AND creado_en_unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.cierres_cotidianos_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.eventos_asistenciales WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.eventos_clinicos WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.traslados_residente WHERE centro_id = @centro_id AND (unidad_origen_id = @unidad_id OR unidad_destino_id = @unidad_id))
        THROW 51196, 'UNIT_SERVICE_TYPE_IMMUTABLE', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @linea UNIQUEIDENTIFIER = NEWID();

    -- Si deja al centro sin ninguna unidad de Centro de Día activa con la asistencia encendida, la apaga, como corregir_servicio_centro (fila de Plataforma y su auditoría).
    DECLARE @interruptor INT, @activa BIT;
    SELECT TOP (1) @interruptor = numero, @activa = activa FROM dbo.asistencia_centro WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id ORDER BY numero DESC;
    IF @actual = N'CENTRO_DE_DIA' AND @activa = 1
       AND NOT EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                        WHERE centro_id = @centro_id AND id <> @unidad_id AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA')
    BEGIN
        DECLARE @apagado UNIQUEIDENTIFIER = NEWID();
        INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (@apagado, @centro_id, @interruptor + 1, 0, 0, 0, @cuenta_id, N'PLATAFORMA', @ahora);
        INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'ATTENDANCE', @apagado, N'ATTENDANCE_CENTER_OFF', @ahora);
    END;

    -- Primero la línea (la primera de una unidad anterior al 0126 puede ser esta, sin ALTA) y después el tipo, que la exige (TR_units_service_type_guard).
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @unidad_id,
            ISNULL((SELECT MAX(h.numero) FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK) WHERE h.unidad_id = @unidad_id), 0) + 1,
            @tipo_codigo, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);
    UPDATE dbo.unidades SET tipo_de_servicio = @tipo_codigo WHERE centro_id = @centro_id AND id = @unidad_id;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'UNIT_SERVICE_TYPE', @linea, N'UNIT_SERVICE_TYPE_CHANGE', @ahora);

    COMMIT TRANSACTION;
END;
GO
