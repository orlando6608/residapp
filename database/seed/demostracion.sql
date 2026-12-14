/*
 * Centro de demostración del entorno de desarrollo (Azure dev y la base local de la aplicación). Exclusivamente ficticio. NO ejecutar contra un
 * entorno con datos reales. Es el centro de las demostraciones a terceros; no se usa para las guías de CJ (Los Almendros) ni para las pruebas.
 *
 * «Centro de demostración (ficticio)», con dos servicios (ADR 0020):
 *   Unidad «Residencia»     Edificio principal, Planta baja, habitaciones 1 a 4 con plazas A y B. Equipo «Enfermería Residencia» (Eva e Inés).
 *   Unidad «Centro de Día»  Sin habitaciones.
 * Cuentas (juego «demo», sin contraseña: se dan de alta con su invitación; alta-juego.js con JUEGO=demo):
 *   demo-administracion      Administración principal de las dos unidades
 *   demo-direccion           Dirección Clínica de las dos unidades: lectura clínica auditada, rangos, plazos y revisión de calidad
 *   demo-medicina            Medicina de las dos unidades, con permiso de basal y de la ficha de antecedentes
 *   demo-enfermeria-eva      Enfermería de las dos unidades, miembro del equipo de la Residencia; mismos permisos que la de Los Almendros
 *   demo-enfermeria-ines     Igual que Eva (dos personas de la misma unidad, para el relevo entre turnos)
 *   demo-auxiliar-lara       Auxiliar de las dos unidades; los residentes se los asigna el guion de preparación
 *   demo-familiar            Portal Familiar; el vínculo con el residente lo hace el guion de preparación
 * Plataforma es la cuenta plataforma-orlando (centros_prueba.sql): el centro nace como lo daría de alta ella, con los mismos procedimientos.
 *
 * Sin residentes: los da de alta, de baja y prepara antes de cada ensayo .claude/skills/probar-en-navegador/preparar-demo.js, por la aplicación.
 * Tampoco enciende la asistencia ni el regreso a casa del Centro de Día: lo hace ese guion como Administración, para que quede la auditoría.
 *
 * Idempotente: si ya existe el centro DEMOSTRACION, no hace nada. Si todavía no existe plataforma-orlando (base recién creada), tampoco: lo hará la
 * siguiente aplicación de las semillas. Todo o nada: una transacción con XACT_ABORT. No se puede reiniciar (la auditoría es inmutable y no hay borrados).
 */

SET QUOTED_IDENTIFIER ON;
GO

SET XACT_ABORT ON;
GO

DECLARE @ActorId UNIQUEIDENTIFIER, @ActorScopeId UNIQUEIDENTIFIER;
SELECT @ActorId = account.id, @ActorScopeId = profile.id
  FROM dbo.cuentas account
  JOIN dbo.ambitos_perfil profile ON profile.cuenta_id = account.id AND profile.perfil_codigo = 'PLATAFORMA' AND profile.estado = 'ACTIVE'
 WHERE account.sujeto_externo = 'plataforma-orlando';

IF @ActorId IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.centros WHERE codigo = 'DEMOSTRACION')
BEGIN
    -- Los procedimientos del alta comprueban que quien llama es Plataforma, como en la aplicación (SqlConnectionFactory).
    EXEC sys.sp_set_session_context @key = N'sujeto_externo', @value = N'plataforma-orlando', @read_only = 1;
    EXEC sys.sp_set_session_context @key = N'ambito_perfil_id', @value = @ActorScopeId, @read_only = 1;

    BEGIN TRANSACTION;

    DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
    DECLARE @CenterId UNIQUEIDENTIFIER = NEWID(), @BuildingId UNIQUEIDENTIFIER = NEWID(), @FloorId UNIQUEIDENTIFIER = NEWID();
    DECLARE @ResidenceId UNIQUEIDENTIFIER = NEWID(), @DayCenterId UNIQUEIDENTIFIER = NEWID(), @TeamId UNIQUEIDENTIFIER = NEWID();
    DECLARE @Reference NVARCHAR(40), @Requested DATETIME2(3) = DATEADD(MINUTE, -1, @Now);

    DECLARE @Accounts TABLE (id UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(), scope_id UNIQUEIDENTIFIER NOT NULL DEFAULT NEWID(), rol NVARCHAR(20),
                             perfil VARCHAR(32), nombre NVARCHAR(200), unidades BIT);
    INSERT INTO @Accounts (rol, perfil, nombre, unidades)
    VALUES ('administracion', 'ADMINISTRACION', N'Administración (demostración)', 1),
           ('direccion', 'DIRECCION_CLINICA', N'Dirección Clínica (demostración)', 1),
           ('medicina', 'MEDICINA', N'Medicina (demostración)', 1),
           ('enfermeria-eva', 'ENFERMERIA', N'Eva · Enfermería (demostración)', 1),
           ('enfermeria-ines', 'ENFERMERIA', N'Inés · Enfermería (demostración)', 1),
           ('auxiliar-lara', 'AUXILIAR', N'Lara · Auxiliar (demostración)', 1),
           ('familiar', 'FAMILIAR', N'Familiar (demostración)', 0);
    DECLARE @AdminId UNIQUEIDENTIFIER = (SELECT id FROM @Accounts WHERE rol = 'administracion');
    DECLARE @DirectionId UNIQUEIDENTIFIER = (SELECT id FROM @Accounts WHERE rol = 'direccion');

    -- 1. El centro, como lo da de alta Plataforma (SqlPlatformCenterRepository): primero la Residencia, con su primera unidad.
    INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@CenterId, 'DEMOSTRACION', N'Centro de demostración (ficticio)', 'ACTIVE', @Now);
    EXEC dbo.fijar_servicio_inicial_centro @CenterId, N'RESIDENCIA', @ActorId;

    INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en)
    SELECT id, 'demo-' + rol, nombre, 'ACTIVE', @Now FROM @Accounts;

    INSERT INTO dbo.edificios (id, centro_id, nombre_visible, creado_en, creado_por_cuenta_id) VALUES (@BuildingId, @CenterId, N'Edificio principal', @Now, @AdminId);
    INSERT INTO dbo.plantas (id, centro_id, edificio_id, nombre_visible, creado_en, creado_por_cuenta_id)
    VALUES (@FloorId, @CenterId, @BuildingId, N'Planta baja', @Now, @AdminId);

    INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, edificio_id, planta_id, tipo_de_servicio)
    VALUES (@ResidenceId, @CenterId, 'RESIDENCIA', N'Residencia', 'ACTIVE', @Now, @BuildingId, @FloorId, N'RESIDENCIA');
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), centro_id, id, 1, tipo_de_servicio, N'ALTA', @ActorId, N'PLATAFORMA', creado_en FROM dbo.unidades WHERE id = @ResidenceId;

    INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, creado_en, creado_por_cuenta_id)
    SELECT NEWID(), @CenterId, @ResidenceId, room.number, @Now, @AdminId FROM (VALUES (N'1'), (N'2'), (N'3'), (N'4')) AS room(number);
    INSERT INTO dbo.plazas (id, centro_id, unidad_id, habitacion_id, nombre_visible, creado_en, creado_por_cuenta_id)
    SELECT NEWID(), room.centro_id, room.unidad_id, room.id, place.name, @Now, @AdminId
      FROM dbo.habitaciones room CROSS JOIN (VALUES (N'A'), (N'B')) AS place(name)
     WHERE room.centro_id = @CenterId;

    -- Zona, horario de los comunicados y plazos de partida, como en el alta (scripts 0109, 0114 y 0119).
    INSERT INTO dbo.zonas_centro (id, centro_id, numero, zona_codigo, motivo_codigo, franjas_afectadas, citas_afectadas, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @CenterId, 1, N'Europe/Madrid', N'ALTA', 0, 0, @ActorId, N'PLATAFORMA', @Now);
    EXEC dbo.fijar_horario_inicial_centro @CenterId;
    EXEC dbo.fijar_plazos_iniciales_centro @CenterId;

    -- 2. El Centro de Día, añadido como lo haría Plataforma (constancia incluida), y su unidad.
    EXEC dbo.anadir_servicio_centro @CenterId, N'CENTRO_DE_DIA', N'OTRO', @Requested, @ActorId, @Reference OUTPUT;
    EXEC dbo.crear_unidad_plataforma @CenterId, @DayCenterId, N'CENTRO-DE-DIA', N'Centro de Día', N'CENTRO_DE_DIA', N'OTRO', @Requested, @ActorId, @Reference OUTPUT;

    -- 3. Los ámbitos de cada cuenta. La Administración la concede Plataforma; el resto, la Administración.
    INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
    SELECT scope_id, id, @CenterId, perfil, 'ACTIVE', @Now, CASE WHEN rol = 'administracion' THEN @ActorId ELSE @AdminId END FROM @Accounts;

    INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
    SELECT NEWID(), account.scope_id, @CenterId, unit.id, @Now, CASE WHEN account.rol = 'administracion' THEN @ActorId ELSE @AdminId END
      FROM @Accounts account CROSS JOIN (VALUES (@ResidenceId), (@DayCenterId)) AS unit(id)
     WHERE account.unidades = 1;

    -- Administración principal (0047).
    INSERT INTO dbo.administraciones_principales_cambios
        (id, centro_id, ambito_perfil_id, numero, principal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), @CenterId, scope_id, 1, 1, @ActorId, 'PLATAFORMA', @Now FROM @Accounts WHERE rol = 'administracion';

    -- Los mismos permisos que las cuentas de Los Almendros (centros_prueba.sql).
    INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
    SELECT NEWID(), account.scope_id, @CenterId, permission.codigo, @Now, @AdminId
      FROM @Accounts account
      JOIN (VALUES
               ('ENFERMERIA', 'BASELINE_INITIAL_COMPLETE'), ('ENFERMERIA', 'BASELINE_REEVALUATE'), ('ENFERMERIA', 'RESIDENT_PHOTO_MANAGE'),
               ('ENFERMERIA', 'HEALTH_BACKGROUND_EDIT'), ('ENFERMERIA', 'EXTERNAL_APPOINTMENT_MANAGE'),
               ('MEDICINA', 'BASELINE_INITIAL_COMPLETE'), ('MEDICINA', 'BASELINE_REEVALUATE'), ('MEDICINA', 'HEALTH_BACKGROUND_EDIT'),
               ('DIRECCION_CLINICA', 'CLINICAL_DETAIL_READ'), ('DIRECCION_CLINICA', 'REFERENCE_RANGES_MANAGE'),
               ('DIRECCION_CLINICA', 'PROCESS_DEADLINES_MANAGE'), ('DIRECCION_CLINICA', 'QUALITY_REVIEW')) AS permission(perfil, codigo)
        ON permission.perfil = account.perfil;

    -- 4. Turnos y el equipo de Enfermería de la Residencia (0027), sin planificación: el equipo entrante de la transferencia de un seguimiento.
    INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, creado_en, creado_por_cuenta_id)
    VALUES (NEWID(), @CenterId, N'Mañana', '08:00', '15:00', @Now, @AdminId),
           (NEWID(), @CenterId, N'Tarde', '15:00', '22:00', @Now, @AdminId),
           (NEWID(), @CenterId, N'Noche', '22:00', '08:00', @Now, @AdminId);

    INSERT INTO dbo.equipos (id, centro_id, unidad_id, nombre_visible, creado_en, creado_por_cuenta_id)
    VALUES (@TeamId, @CenterId, @ResidenceId, N'Enfermería Residencia', @Now, @AdminId);
    INSERT INTO dbo.equipos_miembros (id, centro_id, equipo_id, cuenta_id, concedido_en, concedido_por_cuenta_id)
    SELECT NEWID(), @CenterId, @TeamId, id, @Now, @AdminId FROM @Accounts WHERE perfil = 'ENFERMERIA';

    -- 5. Rangos de referencia con los valores sugeridos (VitalSignReferenceRanges.Suggested, los mismos que Los Almendros) y su historial (0008).
    DECLARE @Ranges TABLE (code NVARCHAR(32), minimum DECIMAL(6, 1), maximum DECIMAL(6, 1));
    INSERT INTO @Ranges VALUES
        ('TEMPERATURA', 36, 36.9), ('TENSION_SISTOLICA', 90, 139), ('TENSION_DIASTOLICA', 60, 89), ('FRECUENCIA_CARDIACA', 60, 100),
        ('FRECUENCIA_RESPIRATORIA', 12, 20), ('SATURACION_O2', 95, 100), ('GLUCEMIA', 70, 120);
    INSERT INTO dbo.rangos_referencia_constantes (centro_id, constante_codigo, minimo, maximo) SELECT @CenterId, code, minimum, maximum FROM @Ranges;
    INSERT INTO dbo.rangos_referencia_constantes_historial
        (id, centro_id, constante_codigo, minimo_anterior, maximo_anterior, minimo_nuevo, maximo_nuevo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), @CenterId, code, NULL, NULL, minimum, maximum, @DirectionId, 'DIRECCION_CLINICA', @Now FROM @Ranges;

    -- 6. La persona del Portal Familiar, con su cuenta y sin residente: el vínculo lo hace el guion de preparación.
    INSERT INTO dbo.familiares (id, centro_id, nombre_visible, telefono, creado_por_cuenta_id, creado_en, cuenta_id)
    SELECT NEWID(), @CenterId, N'Familiar de demostración (ficticio)', '600000009', @AdminId, @Now, id FROM @Accounts WHERE rol = 'familiar';

    COMMIT TRANSACTION;
END
GO

SELECT account.sujeto_externo AS Cuenta, profile.perfil_codigo AS Perfil,
       (SELECT COUNT(*) FROM dbo.ambitos_perfil_unidad unit WHERE unit.ambito_perfil_id = profile.id) AS Unidades
  FROM dbo.cuentas account
  JOIN dbo.ambitos_perfil profile ON profile.cuenta_id = account.id
 WHERE account.sujeto_externo LIKE 'demo-%'
 ORDER BY account.sujeto_externo;
