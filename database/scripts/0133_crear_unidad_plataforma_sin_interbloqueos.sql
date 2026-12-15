/*
 * 0133 — Crear una unidad de Plataforma deja de interbloquearse (error 1205) con la corrección del servicio de otro centro.
 *
 * crear_unidad_plataforma (0127) comprobaba el código y el nombre, y contaba las peticiones del centro, sin buscar por un índice: SQL Server podía recorrer las dos tablas enteras y esperaba a
 * las filas de otro centro que se estaba corrigiendo (corregir_servicio_centro), que a su vez esperaba a las unidades retenidas por la primera. Se cancelaba una de las dos, sin dejar datos a
 * medias. Con pocas filas fallaba 3 de cada 4 veces en la prueba local (SegundoServicioTests.Corregir_el_servicio_de_unos_centros_y_crear_unidades_en_otros_a_la_vez_no_se_estorban).
 *
 * Ahora las tres lecturas buscan por el centro (FORCESEEK), como en el 0118 y el 0131, y las dos de unidades ya no reservan huecos (HOLDLOCK), que llegaban a la clave del centro vecino: toda vía
 * que crea o cambia unidades bloquea antes la fila de su centro, y eso ya las ordena.
 *
 * Las reglas, los códigos de error y los permisos no cambian. Sin tablas, columnas, índices ni datos nuevos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

/* Repite lo que hace la aplicación al crear una unidad (código y nombre no repetidos, con el centro bloqueado), con su tipo, su línea ALTA con la petición del centro (referencia UNIDAD-0001…,
   consecutiva por centro) y su auditoría, sin unidad_id: no se concede a nadie (ADR 0020, punto 5) y así la Administración la ve en su auditoría (condición 5.2 del DPO). */
ALTER PROCEDURE dbo.crear_unidad_plataforma
    @centro_id       UNIQUEIDENTIFIER,
    @unidad_id       UNIQUEIDENTIFIER,
    @codigo          NVARCHAR(64),
    @nombre          NVARCHAR(200),
    @tipo_codigo     NVARCHAR(16),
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
    IF @tipo_codigo IS NULL OR @tipo_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @tipo_codigo = CASE WHEN @tipo_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Los espacios finales no cuentan al comparar: sin la comprobación de longitud, «OTRO » se guardaría con su espacio.
    IF @canal_codigo IS NULL OR @canal_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO') OR DATALENGTH(@canal_codigo) <> 2 * LEN(@canal_codigo)
       OR @recibida_en IS NULL OR @recibida_en > @ahora
        THROW 51204, 'CENTER_SERVICE_REQUEST_INVALID', 1;
    IF @unidad_id IS NULL OR @codigo IS NULL OR LEN(LTRIM(RTRIM(@codigo))) = 0 OR @nombre IS NULL OR LEN(LTRIM(RTRIM(@nombre))) = 0
        THROW 51212, 'UNIT_SERVICE_TYPE_UNIT_INVALID', 1;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF (SELECT COUNT(*) FROM dbo.servicios_centro WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id) < 2
        THROW 51213, 'UNIT_SERVICE_TYPE_SINGLE_SERVICE', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo_codigo)
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;
    -- Quien crea o cambia una unidad bloquea antes la fila de su centro (arriba): basta leer las de este centro, buscando por él. Con HOLDLOCK y sin índice se bloqueaban también las de otros.
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_code (centro_id, codigo))) WHERE centro_id = @centro_id AND codigo = @codigo)
        THROW 51210, 'UNIT_CODE_TAKEN', 1;
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id))) WHERE centro_id = @centro_id AND nombre_visible = @nombre)
        THROW 51211, 'UNIT_NAME_TAKEN', 1;

    SET @referencia = CONCAT(N'UNIDAD-', FORMAT(1 + (SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WITH (READCOMMITTEDLOCK, FORCESEEK (UX_tsu_referencia (centro_id)))
                                                      WHERE centro_id = @centro_id AND referencia_solicitud IS NOT NULL AND referencia_solicitud LIKE N'UNIDAD-%'), 'D4'));

    INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
    VALUES (@unidad_id, @centro_id, @codigo, @nombre, 'ACTIVE', @ahora, @tipo_codigo);
    INSERT INTO dbo.tipos_servicio_unidad
        (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @unidad_id, 1, @tipo_codigo, N'ALTA', @referencia, @canal_codigo, @recibida_en, @cuenta_id, N'PLATAFORMA', @ahora);

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'UNIT', @unidad_id, N'UNIT_CREATE', @ahora);

    COMMIT TRANSACTION;
END;
GO

COMMIT TRANSACTION;
GO
