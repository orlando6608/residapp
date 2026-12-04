/*
 * 0126 — El tipo de servicio pasa a la unidad: lista de servicios del centro y tipo de cada unidad (ADR 0020, primera mitad; decisiones de Orlando del 2026-12-04 en el apartado
 * «Decidido antes del script 0126» del ADR; lectura de dpo-residapp en docs/privacidad/script-0126-lectura-dpo.md, borrador sin validar).
 *
 * Orlando decidió construir el ADR 0020 en dos pasos. Este es el primero: cambia DE DÓNDE sale el tipo sin cambiar la conducta. Ningún centro puede tener todavía más de un servicio (la vía para
 * añadir el segundo, el horario de comunicados por servicio y las reglas de la asistencia por persona llegan con el 0127), así que en pantalla no cambia nada.
 *
 *   servicios_centro              LA LISTA: qué servicios tiene cada centro. Solo centro y servicio, y solo los vigentes (Orlando, 2026-12-04: dar de baja un servicio quitará su fila y lo
 *                                 histórico vive en la constancia). SIN seguridad por filas, como dbo.centros (0068): el selector de ámbito y las invitaciones la leen antes de tener ámbito
 *                                 en el centro. La aplicación no escribe en ella; solo los procedimientos de abajo, con permisos del dueño.
 *   servicios_centro_constancia   Su constancia, de solo añadir y con seguridad por filas: servicio, número, si queda vigente, motivo, la petición del centro (solo con PETICION_CENTRO, que
 *                                 no se usa hasta el 0127), cuenta, perfil y momento. Sin texto libre ni cifras.
 *   unidades.tipo_de_servicio     El tipo de cada unidad: uno de los servicios del centro al crearla. La aplicación no lo cambia (DENY de columna); solo un procedimiento, para corregir un error
 *                                 de alta de una unidad que nunca ha tenido personas (ADR 0020, punto 6).
 *   tipos_servicio_unidad         La constancia del tipo de cada unidad, de solo añadir: la línea ALTA de cada unidad nueva (con la cuenta y el perfil de quien la crea) y las ERROR_DE_ALTA.
 *                                 Plataforma solo lee las líneas que firma Plataforma (Orlando, 2026-12-04, recomendación del DPO): no ve las cuentas de la Administración de los centros.
 *   fijar_servicio_inicial_centro El servicio con el que nace un centro (motivo ALTA_CENTRO, sin petición: es el mismo acto que el alta del centro). Solo Plataforma.
 *   corregir_servicio_centro      Sustituye a corregir_tipo_servicio_centro (0113, 0120), que se borra: corrige el servicio de un centro con UN solo servicio, sin ninguna persona y sin
 *                                 habitaciones activas si pasa a Centro de Día (decisiones 3 y 4 del ADR). Cambia la lista y el tipo de todas sus unidades, con una línea de constancia por
 *                                 unidad; si deja de ser Centro de Día apaga la asistencia; conserva lo del 0120 (el horario nunca cambiado pasa al del servicio nuevo).
 *
 * Lo que se retira: la columna centros.tipo_de_servicio (con su valor por defecto, su CHECK, su disparador de guarda y su DENY de columna). Lo que NO se borra: tipos_servicio_centro, que es prueba
 * de lo contratado; deja de admitir filas (sin excepción, tampoco para el dueño) y Plataforma la sigue viendo junto a la constancia nueva.
 *
 * Los datos que ya existen (decisión 1 del ADR): cada centro, salvo el reservado PLATAFORMA, recibe en la lista su tipo actual; cada unidad, activa o no, toma el tipo de su centro. Sin líneas de
 * constancia: sin línea significa «anterior al script», como en 0113. Si el centro reservado tuviera unidades, el script se detiene (no son un servicio y no se les inventa tipo).
 *
 * PROVISIONAL HASTA EL 0127 (condición 5 del DPO). Hasta que existan las reglas de la asistencia por persona, la base impide que un centro tenga más de un servicio, y las reglas de la asistencia
 * (marcas, pauta y ausencias) miran «el centro tiene el servicio de Centro de Día», que con un solo servicio es exactamente lo de hoy. El 0127 levanta las dos cosas a la vez. También hasta el
 * 0127 la base rechaza el motivo PETICION_CENTRO: no hay vía para añadir ni dar de baja un servicio.
 *
 * Como la columna en 0113, la lista no cambia sin su constancia ni siendo dueño: la línea se escribe antes, en la misma transacción, y el disparador de la lista la exige (y, si es una
 * corrección, el centro sin personas).
 *
 * LA TRAMPA DE ESTE DISEÑO, como en 0113: un procedimiento con los permisos del dueño se salta la seguridad por filas, así que cada uno comprueba POR SU CUENTA que el ámbito activo de la sesión
 * es un ámbito vigente de Plataforma de la cuenta indicada, y lee a las personas con READCOMMITTEDLOCK (con aislamiento por versiones, el de Azure SQL, una lectura normal no vería un alta a
 * medias). La corrección bloquea la fila del centro (XLOCK) y las de su lista: un alta de residente o de familiar (clave ajena al centro) o una unidad nueva (su disparador lee la lista con
 * bloqueo) que empiecen después esperan, y la unidad que llegue con el servicio anterior se rechaza. Solo devuelven éxito o un código cerrado.
 *
 * Las lecturas de los disparadores y procedimientos nuevos buscan por índice (FORCESEEK) en las filas de su centro o de su unidad: sin aislamiento por versiones (SQL Server local, la CI) o con
 * READCOMMITTEDLOCK, recorrer la tabla entera esperaba las filas a medias de otras altas, y dos altas a la vez se esperaban la una a la otra (interbloqueo).
 * Si la lectura lleva una desigualdad (x.id <> i.id), nombra el índice: sin él, «buscar» por la clave primaria en dos tramos (menor y mayor) es recorrer la tabla.
 *
 * La auditoría la escriben los procedimientos en la misma transacción, sin el tipo: una CENTER_SERVICE_TYPE_CHANGE por corrección (el identificador es el de la línea del servicio nuevo; las
 * líneas del centro y de cada unidad llevan la misma cuenta y el mismo momento) y, si apaga la asistencia, la ATTENDANCE_CENTER_OFF de esa fila, como cuando la apaga la Administración.
 *
 * Plazo de conservación de las dos constancias y de tipos_servicio_centro: sin decidir (docs/privacidad/expurgo-y-supresion.md). Son inmutables: un expurgo futuro exigirá un procedimiento escrito.
 * residapp_tareas no recibe nada.
 *
 * Errores nuevos: 51190 a 51198 (los del centro conservan los códigos de 0113).
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF DATABASE_PRINCIPAL_ID(N'residapp_aplicacion') IS NULL
    THROW 51190, 'ROL_APLICACION_NO_EXISTE: aplica antes 0091', 1;
IF OBJECT_ID(N'dbo.corregir_tipo_servicio_centro', N'P') IS NULL OR OBJECT_ID(N'dbo.asistencia_centro', N'U') IS NULL
    THROW 51190, 'FALTAN_0113_A_0120: aplica antes los scripts del tipo de servicio y de la asistencia', 1;
IF EXISTS (SELECT 1 FROM dbo.unidades u JOIN dbo.centros c ON c.id = u.centro_id WHERE c.codigo = N'PLATAFORMA')
    THROW 51190, 'EL_CENTRO_PLATAFORMA_TIENE_UNIDADES: no son un servicio; revisalas a mano antes de aplicar 0126', 1;
GO

/* ---- 1. La lista de servicios del centro ---- */

-- El servicio se guarda siempre con su valor canónico: SQL Server ignora los espacios finales al comparar, también en binario, y LEN no los cuenta.
CREATE TABLE dbo.servicios_centro (
    centro_id        UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_sc_centro REFERENCES dbo.centros(id),
    servicio_codigo  NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_servicios_centro PRIMARY KEY (centro_id, servicio_codigo),
    CONSTRAINT CK_sc_servicio CHECK (servicio_codigo IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(servicio_codigo) = 2 * LEN(servicio_codigo))
);
GO

INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo)
SELECT id, tipo_de_servicio FROM dbo.centros WHERE codigo <> N'PLATAFORMA';
GO

/* ---- 2. Su constancia, de solo añadir ---- */

CREATE TABLE dbo.servicios_centro_constancia (
    id                      UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_servicios_centro_constancia PRIMARY KEY,
    centro_id               UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_scc_centro REFERENCES dbo.centros(id),
    servicio_codigo         NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero                  INT NOT NULL,
    vigente                 BIT NOT NULL,
    motivo_codigo           NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    referencia_solicitud    NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    canal_codigo            NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    solicitud_recibida_en   DATETIME2(3) NULL,
    cambiado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_scc_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil     NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en             DATETIME2(3) NOT NULL,
    CONSTRAINT CK_scc_servicio CHECK (servicio_codigo IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(servicio_codigo) = 2 * LEN(servicio_codigo)),
    CONSTRAINT CK_scc_numero CHECK (numero >= 1),
    CONSTRAINT CK_scc_motivo CHECK (motivo_codigo IN (N'ALTA_CENTRO', N'PETICION_CENTRO', N'ERROR_DE_ALTA')),
    -- La línea con la que nace el centro es siempre la 1 de su servicio y lo deja vigente.
    CONSTRAINT CK_scc_alta_centro CHECK (motivo_codigo <> N'ALTA_CENTRO' OR (numero = 1 AND vigente = 1)),
    -- La petición del centro (lista de canales de modulos_centro, 0104): las tres juntas y solo con PETICION_CENTRO. Cada IS NOT NULL es necesario: un CHECK desconocido (NULL) pasa.
    CONSTRAINT CK_scc_peticion CHECK (
        (motivo_codigo = N'PETICION_CENTRO'
            AND referencia_solicitud IS NOT NULL AND LEN(LTRIM(RTRIM(referencia_solicitud))) > 0
            AND canal_codigo IS NOT NULL AND canal_codigo IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO')
            AND solicitud_recibida_en IS NOT NULL AND solicitud_recibida_en <= cambiado_en)
        OR (motivo_codigo <> N'PETICION_CENTRO' AND referencia_solicitud IS NULL AND canal_codigo IS NULL AND solicitud_recibida_en IS NULL)),
    CONSTRAINT CK_scc_perfil CHECK (cambiado_por_perfil = N'PLATAFORMA')
);
CREATE UNIQUE INDEX UX_scc_numero ON dbo.servicios_centro_constancia (centro_id, servicio_codigo, numero);
GO

CREATE TRIGGER dbo.TR_scc_immutable ON dbo.servicios_centro_constancia INSTEAD OF UPDATE, DELETE AS
    THROW 51193, 'CENTER_SERVICES_HISTORY_IMMUTABLE', 1;
GO

/* Solo la escriben los procedimientos (la aplicación tiene DENY; esto cubre además a quien la toque a mano). ALTA_CENTRO es la primera línea del centro. Cada línea sigue a la anterior de su
   servicio y cambia su estado; la primera de un servicio de un centro anterior al script puede ser una corrección, sin línea previa. Cada línea anuncia el cambio de la lista que se hace justo
   después, en la misma transacción (vigente si el servicio aún no está, no vigente si aún está), y TR_sc_reglas exige que la lista acabe como dice la última línea. */
CREATE TRIGGER dbo.TR_scc_valid ON dbo.servicios_centro_constancia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF IS_MEMBER(N'db_owner') = 0
       OR EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    -- Hasta el 0127 no hay vía para añadir ni dar de baja un servicio a petición del centro.
    IF EXISTS (SELECT 1 FROM inserted WHERE motivo_codigo = N'PETICION_CENTRO')
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.motivo_codigo = N'ALTA_CENTRO'
           AND (EXISTS (SELECT 1 FROM dbo.servicios_centro_constancia x WITH (FORCESEEK (UX_scc_numero (centro_id))) WHERE x.centro_id = i.centro_id AND x.id <> i.id)
                -- Ni en un centro que ya tiene servicio (uno anterior al script, sin líneas): la línea del alta precede a su fila de la lista.
                OR EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id)))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.servicios_centro_constancia previous WITH (FORCESEEK)
                 ON previous.centro_id = i.centro_id AND previous.servicio_codigo = i.servicio_codigo AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.vigente = i.vigente))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.vigente = CASE WHEN EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo) THEN 1 ELSE 0 END)
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
END;
GO

-- Seguridad por filas como tipos_servicio_centro (0113): cada centro ve las suyas, Plataforma las de todos; solo se inserta con la cuenta y el perfil del ámbito activo.
ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_o_plataforma(centro_id) ON dbo.servicios_centro_constancia,
    ADD BLOCK PREDICATE seg.fn_estructura_escribe(centro_id, cambiado_por_cuenta_id, cambiado_por_perfil) ON dbo.servicios_centro_constancia AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.servicios_centro_constancia AFTER UPDATE;
GO

/* Las reglas de la lista. El centro de una fila no cambia y el reservado no tiene servicios. Cada centro tocado se queda con un servicio: ninguno sin servicio y, HASTA EL 0127, no más de uno (por
   eso la corrección cambia la fila con un solo UPDATE). Se lee con bloqueo: dos altas a la vez del mismo centro no se ven la una a la otra con aislamiento por versiones. Y buscando solo las filas
   del centro (FORCESEEK): recorriendo la tabla, dos altas de centros distintos a la vez esperaban cada una la fila nueva de la otra (interbloqueo).
   Defensa en profundidad, como TR_centers_service_type_guard (0113) con la columna que se retira: ni siendo dueño cambia la lista sin su constancia. Cada servicio que entra o sale tiene que
   quedar como dice su última línea, y si esa línea es una corrección de error de alta, el centro no puede tener personas. Al cambiar o quitar una fila, la línea es obligatoria; una fila nueva sin
   ninguna línea es la de un centro creado a mano (datos de prueba), igual que un centro anterior al script. */
CREATE TRIGGER dbo.TR_sc_reglas ON dbo.servicios_centro AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
       AND (EXISTS (SELECT centro_id FROM inserted EXCEPT SELECT centro_id FROM deleted) OR EXISTS (SELECT centro_id FROM deleted EXCEPT SELECT centro_id FROM inserted))
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM (SELECT centro_id FROM inserted UNION SELECT centro_id FROM deleted) tocado
         WHERE (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = tocado.centro_id) <> 1)
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;

    DECLARE @cambios TABLE (centro_id UNIQUEIDENTIFIER NOT NULL, servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL, esta BIT NOT NULL,
                            ultima_vigente BIT NULL, ultima_motivo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL);
    INSERT INTO @cambios (centro_id, servicio_codigo, esta, ultima_vigente, ultima_motivo)
    SELECT cambio.centro_id, cambio.servicio_codigo, cambio.esta, ultima.vigente, ultima.motivo_codigo
      FROM (SELECT centro_id, servicio_codigo, CAST(1 AS BIT) AS esta FROM (SELECT centro_id, servicio_codigo FROM inserted EXCEPT SELECT centro_id, servicio_codigo FROM deleted) entra
            UNION ALL
            SELECT centro_id, servicio_codigo, CAST(0 AS BIT) FROM (SELECT centro_id, servicio_codigo FROM deleted EXCEPT SELECT centro_id, servicio_codigo FROM inserted) sale) cambio
      OUTER APPLY (SELECT TOP (1) l.vigente, l.motivo_codigo FROM dbo.servicios_centro_constancia l WITH (FORCESEEK)
                    WHERE l.centro_id = cambio.centro_id AND l.servicio_codigo = cambio.servicio_codigo ORDER BY l.numero DESC) ultima;
    IF EXISTS (SELECT 1 FROM @cambios WHERE ultima_vigente <> esta OR (ultima_vigente IS NULL AND EXISTS (SELECT 1 FROM deleted)))
        THROW 51134, 'CENTER_SERVICE_TYPE_HISTORY_MISSING', 1;
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_motivo = N'ERROR_DE_ALTA'
           AND (EXISTS (SELECT 1 FROM dbo.residentes r WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE r.centro_id = c.centro_id)
                OR EXISTS (SELECT 1 FROM dbo.familiares f WITH (READCOMMITTEDLOCK) WHERE f.centro_id = c.centro_id)))
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
END;
GO

/* ---- 3. El tipo de cada unidad ---- */

ALTER TABLE dbo.unidades ADD tipo_de_servicio NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL;
GO

UPDATE unit SET tipo_de_servicio = center.tipo_de_servicio
  FROM dbo.unidades unit JOIN dbo.centros center ON center.id = unit.centro_id;
GO

-- Sin valor por defecto: quien crea una unidad dice su tipo.
ALTER TABLE dbo.unidades ALTER COLUMN tipo_de_servicio NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL;
ALTER TABLE dbo.unidades ADD CONSTRAINT CK_units_service_type
    CHECK (tipo_de_servicio IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(tipo_de_servicio) = 2 * LEN(tipo_de_servicio));
GO

/* Al crearla, el tipo tiene que ser un servicio del centro. La lista se lee con bloqueo: una unidad que entre mientras se corrige el servicio del centro espera y, si llega con el anterior, se
   rechaza. Con varios servicios, la creará Plataforma (0127). */
CREATE TRIGGER dbo.TR_units_service_type ON dbo.unidades AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio))
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;
END;
GO

/* Defensa en profundidad del punto 6 del ADR: el tipo solo cambia con permisos del dueño, a un servicio del centro, si la última línea de constancia de la unidad es una ERROR_DE_ALTA con ese
   tipo, si la unidad nunca ha tenido a nadie (ningún intervalo de ubicación, abierto o cerrado) y, si deja de ser de Residencia, sin habitaciones activas. En el 0126 solo lo cambia
   corregir_servicio_centro, con el centro sin personas; la corrección unidad a unidad (0127) añadirá su propia comprobación y el bloqueo por UX_units_center_id (ADR 0020, «Consecuencias»). No se
   toca TR_units_guard (0025). */
CREATE TRIGGER dbo.TR_units_service_type_guard ON dbo.unidades AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(tipo_de_servicio)
        RETURN;
    IF NOT EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id WHERE i.tipo_de_servicio <> d.tipo_de_servicio)
        RETURN;
    IF IS_MEMBER(N'db_owner') = 0
       OR EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.tipo_de_servicio <> d.tipo_de_servicio
           AND (NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio)
                OR NOT EXISTS (
                    SELECT 1 FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK)
                     WHERE h.unidad_id = i.id AND h.motivo_codigo = N'ERROR_DE_ALTA' AND h.tipo_codigo = i.tipo_de_servicio
                       AND h.numero = (SELECT MAX(x.numero) FROM dbo.tipos_servicio_unidad x WITH (FORCESEEK) WHERE x.unidad_id = i.id))
                OR EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente r WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE r.centro_id = i.centro_id AND r.unidad_id = i.id)
                OR (i.tipo_de_servicio <> N'RESIDENCIA'
                    AND EXISTS (SELECT 1 FROM dbo.habitaciones h WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE h.centro_id = i.centro_id AND h.unidad_id = i.id AND h.estado = 'ACTIVE'))))
        THROW 51196, 'UNIT_SERVICE_TYPE_IMMUTABLE', 1;
END;
GO

/* ---- 4. La constancia del tipo de cada unidad ---- */

CREATE TABLE dbo.tipos_servicio_unidad (
    id                      UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_tipos_servicio_unidad PRIMARY KEY,
    centro_id               UNIQUEIDENTIFIER NOT NULL,
    unidad_id               UNIQUEIDENTIFIER NOT NULL,
    numero                  INT NOT NULL,
    tipo_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo           NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    referencia_solicitud    NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    canal_codigo            NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    solicitud_recibida_en   DATETIME2(3) NULL,
    cambiado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_tsu_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil     NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en             DATETIME2(3) NOT NULL,
    CONSTRAINT FK_tsu_unidad FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_tsu_numero CHECK (numero >= 1),
    CONSTRAINT CK_tsu_tipo CHECK (tipo_codigo IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(tipo_codigo) = 2 * LEN(tipo_codigo)),
    CONSTRAINT CK_tsu_motivo CHECK (motivo_codigo IN (N'ALTA', N'ERROR_DE_ALTA')),
    CONSTRAINT CK_tsu_alta CHECK (motivo_codigo <> N'ALTA' OR numero = 1),
    -- Crea unidades la Administración (centro con un servicio) o Plataforma; solo Plataforma corrige.
    CONSTRAINT CK_tsu_perfil CHECK (cambiado_por_perfil IN (N'ADMINISTRACION', N'PLATAFORMA') AND (motivo_codigo <> N'ERROR_DE_ALTA' OR cambiado_por_perfil = N'PLATAFORMA')),
    -- La petición del centro, para las unidades que cree Plataforma en un centro con varios servicios (0127): las tres juntas o ninguna.
    CONSTRAINT CK_tsu_peticion CHECK (
        (referencia_solicitud IS NULL AND canal_codigo IS NULL AND solicitud_recibida_en IS NULL)
        OR (referencia_solicitud IS NOT NULL AND LEN(LTRIM(RTRIM(referencia_solicitud))) > 0
            AND canal_codigo IS NOT NULL AND canal_codigo IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO')
            AND solicitud_recibida_en IS NOT NULL AND solicitud_recibida_en <= cambiado_en
            AND motivo_codigo = N'ALTA' AND cambiado_por_perfil = N'PLATAFORMA'))
);
CREATE UNIQUE INDEX UX_tsu_numero ON dbo.tipos_servicio_unidad (unidad_id, numero);
GO

CREATE TRIGGER dbo.TR_tsu_immutable ON dbo.tipos_servicio_unidad INSTEAD OF UPDATE, DELETE AS
    THROW 51197, 'UNIT_SERVICE_TYPE_HISTORY_IMMUTABLE', 1;
GO

/* ALTA: solo la de una unidad recién creada, con su tipo, en el mismo instante que la unidad (unidades.creado_en), sin ninguna otra línea y creada después de aplicar este script (su
   fila de dbo.scripts_aplicados; sin ella, ninguna): así nadie se atribuye el alta de una unidad anterior al script, que se queda sin línea, aunque copie su instante y su tipo (condición 3
   del DPO y su segunda lectura). Hasta el 0127 ninguna línea lleva la petición del centro. ERROR_DE_ALTA: solo con permisos del dueño, sigue a la anterior (o es la primera de una
   unidad anterior al script) y cambia de verdad el tipo; la línea se escribe ANTES de cambiar la unidad, que es lo que comprueba TR_units_service_type_guard. */
CREATE TRIGGER dbo.TR_tsu_valid ON dbo.tipos_servicio_unidad AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
         WHERE i.motivo_codigo = N'ALTA'
           AND (i.cambiado_en <> u.creado_en OR i.tipo_codigo <> u.tipo_de_servicio
                OR u.creado_en <= ISNULL((SELECT s.aplicado_en FROM dbo.scripts_aplicados s WHERE s.nombre = N'0126_servicios_centro_tipo_unidad.sql'), CONVERT(DATETIME2(3), '9999-12-31'))
                OR EXISTS (SELECT 1 FROM dbo.tipos_servicio_unidad x WITH (FORCESEEK (UX_tsu_numero (unidad_id))) WHERE x.unidad_id = i.unidad_id AND x.id <> i.id)))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted WHERE referencia_solicitud IS NOT NULL)
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE motivo_codigo = N'ERROR_DE_ALTA')
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
          LEFT JOIN dbo.tipos_servicio_unidad previous WITH (FORCESEEK) ON previous.unidad_id = i.unidad_id AND previous.numero = i.numero - 1
         WHERE i.motivo_codigo = N'ERROR_DE_ALTA' AND ((i.numero > 1 AND previous.id IS NULL) OR i.tipo_codigo = u.tipo_de_servicio))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
END;
GO

/* Quién lee la constancia de las unidades: cada centro todas las suyas; Plataforma solo las que firma Plataforma (Orlando, 2026-12-04). El tipo actual de cada unidad lo sigue viendo en
   dbo.unidades. Repite el cuerpo de fn_centro_o_plataforma (0090) sin llamarla, como las demás funciones de la política. */
CREATE FUNCTION seg.fn_tipo_unidad_visible(@centro_id UNIQUEIDENTIFIER, @perfil_autor NVARCHAR(32))
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS permitido
     WHERE IS_MEMBER(N'db_owner') = 1
        OR EXISTS (
            SELECT 1
              FROM dbo.ambitos_perfil ambito
              JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
             WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
               AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
               AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL
               AND cuenta.estado = 'ACTIVE'
               AND (ambito.centro_id = @centro_id OR (ambito.perfil_codigo = N'PLATAFORMA' AND @perfil_autor = N'PLATAFORMA')));
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_tipo_unidad_visible(centro_id, cambiado_por_perfil) ON dbo.tipos_servicio_unidad,
    ADD BLOCK PREDICATE seg.fn_estructura_escribe(centro_id, cambiado_por_cuenta_id, cambiado_por_perfil) ON dbo.tipos_servicio_unidad AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.tipos_servicio_unidad AFTER UPDATE;
GO

/* ---- 5. El interruptor de la asistencia: Plataforma puede apagarlo (solo la corrección del servicio del centro) ---- */

ALTER TABLE dbo.asistencia_centro DROP CONSTRAINT CK_asc_perfil;
ALTER TABLE dbo.asistencia_centro ADD CONSTRAINT CK_asc_perfil
    CHECK (cambiado_por_perfil = 'ADMINISTRACION' OR (cambiado_por_perfil = 'PLATAFORMA' AND activa = 0 AND confirma_informada = 0 AND confirma_eipd = 0));
GO

-- Encender exige que el centro tenga el servicio de Centro de Día; apagar no se impide nunca. Una fila de Plataforma solo la escribe un procedimiento. La secuencia, como en 0115.
CREATE OR ALTER TRIGGER dbo.TR_asc_reglas ON dbo.asistencia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE cambiado_por_perfil = N'PLATAFORMA')
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

/* ---- 6. Las reglas de la asistencia leen la lista (PROVISIONAL HASTA EL 0127: «el centro tiene el servicio de Centro de Día»). El resto de cada disparador queda como en 0116 a 0118. ---- */

CREATE OR ALTER TRIGGER dbo.TR_asd_reglas ON dbo.asistencia_dia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.fecha > CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE)
            OR i.fecha < CAST(CAST(r.creado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE))
        THROW 51154, 'ASSISTANCE_DATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_dia previous WITH (FORCESEEK (UX_asd_numero (centro_id, residente_id, fecha, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.fecha = i.fecha AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.estado_codigo = i.estado_codigo AND ISNULL(previous.causa_codigo, N'') = ISNULL(i.causa_codigo, N'') AND ISNULL(previous.nota, N'') = ISNULL(i.nota, N''))))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

CREATE OR ALTER TRIGGER dbo.TR_asp_reglas ON dbo.asistencia_pauta AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_pauta previous WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.dias_esperados = i.dias_esperados))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
    -- La primera versión vale desde siempre.
    IF EXISTS (SELECT 1 FROM inserted i WHERE i.numero = 1 AND i.vigente_desde <> '00010101')
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
    -- Una versión nueva: no anterior a la que está en vigor hoy, ni posterior a hoy + 90 días (hoy, en la zona del centro).
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) AS hoy) t
          OUTER APPLY (SELECT TOP (1) p.vigente_desde FROM dbo.asistencia_pauta p WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id)))
                        WHERE p.centro_id = i.centro_id AND p.residente_id = i.residente_id AND p.numero < i.numero AND p.vigente_desde <= t.hoy
                        ORDER BY p.numero DESC) inforce
         WHERE i.numero > 1 AND (i.vigente_desde > DATEADD(DAY, 90, t.hoy) OR i.vigente_desde < ISNULL(inforce.vigente_desde, '00010101')))
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
END;
GO

CREATE OR ALTER TRIGGER dbo.TR_aup_reglas ON dbo.ausencias_programadas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    -- Una anulación o un acortamiento remite a una REGISTRADA del mismo centro y residente, todavía no anulada.
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id
                AND base.id = i.ausencia_id AND base.tipo_codigo = N'REGISTRADA'
         WHERE i.tipo_codigo IN (N'ANULADA', N'ACORTADA')
           AND (base.id IS NULL
                OR EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = base.id
                              AND anulada.tipo_codigo = N'ANULADA' AND anulada.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    -- Un acortamiento termina antes del último día vigente y no antes del primero.
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
            ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id AND base.id = i.ausencia_id
         WHERE i.tipo_codigo = N'ACORTADA'
           AND (i.hasta < base.desde
                OR i.hasta >= (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                                WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = base.id
                                  AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA') AND x.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    -- Sin solapes entre ausencias vigentes del mismo residente.
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ausencias_programadas other WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id)))
            ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.tipo_codigo = N'REGISTRADA' AND other.id <> i.id
         WHERE i.tipo_codigo = N'REGISTRADA'
           AND NOT EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = other.id
                              AND anulada.tipo_codigo = N'ANULADA')
           AND other.desde <= i.hasta
           AND (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = other.id
                   AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA')) >= i.desde)
        THROW 51156, 'ASSISTANCE_ABSENCE_OVERLAP', 1;
END;
GO

/* ---- 7. El horario inicial de comunicados sale del servicio de la lista (hasta el 0127, el único del centro) ---- */

CREATE OR ALTER PROCEDURE dbo.fijar_horario_inicial_centro
    @centro_id UNIQUEIDENTIFIER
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
           AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51140, 'FAMILY_SCHEDULE_INITIAL_FORBIDDEN', 1;

    DECLARE @tipo NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @tipo = MAX(service.servicio_codigo)
      FROM dbo.servicios_centro service WITH (FORCESEEK)
      JOIN dbo.centros center ON center.id = service.centro_id AND center.codigo <> N'PLATAFORMA'
     WHERE service.centro_id = @centro_id;
    IF @servicios <> 1
        THROW 51141, 'FAMILY_SCHEDULE_INITIAL_CENTER_INVALID', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro WHERE centro_id = @centro_id)
        INSERT INTO dbo.comunicados_horario_centro (centro_id, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
        VALUES (@centro_id,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN CAST('18:00' AS TIME(0)) ELSE CAST('19:00' AS TIME(0)) END,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN 30 ELSE 60 END,
                N'SEMANAL');
END;
GO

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

/* ---- 9. La corrección del servicio de un centro (sustituye a corregir_tipo_servicio_centro) ---- */

DROP PROCEDURE dbo.corregir_tipo_servicio_centro;
GO

CREATE PROCEDURE dbo.corregir_servicio_centro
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

    -- El centro bloqueado hasta el final: un alta de residente o de familiar (clave ajena al centro) espera, como en 0113.
    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;

    DECLARE @actual NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @actual = MAX(servicio_codigo) FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id;
    -- Solo un centro con un servicio; con varios (0127) se corrige unidad a unidad (ADR 0020, punto 6). Hasta el 0127 la base no admite más de uno.
    IF @servicios <> 1
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF @actual = @servicio_codigo
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
    -- Sin ninguna persona (residentes de cualquier estado ni familiares) y, como defensa, sin ninguna unidad que haya tenido a alguien. Un solo código para todo: no dice cuál.
    IF EXISTS (SELECT 1 FROM dbo.residentes WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.familiares WITH (READCOMMITTEDLOCK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
    -- Decisión 4 del ADR, aplicada a todas sus unidades: las habitaciones solo existen en una Residencia; las desactiva antes la Administración, que después ya no vería esa pantalla.
    IF @servicio_codigo <> N'RESIDENCIA'
       AND EXISTS (SELECT 1 FROM dbo.habitaciones WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND estado = 'ACTIVE')
        THROW 51190, 'CENTER_SERVICE_TYPE_HAS_ROOMS', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @linea UNIQUEIDENTIFIER = NEWID();

    -- 1. Si deja de ser Centro de Día, la asistencia se apaga (decisión 3 del ADR), con su auditoría, como cuando la apaga la Administración.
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

    -- 2. La constancia del centro, antes que la lista (que la exige): el anterior deja de estar vigente y el nuevo lo está. La primera línea de un centro anterior al script es una de estas.
    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @actual,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @actual), 0) + 1,
            0, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);
    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1,
            1, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);

    -- 3. La lista, con un solo UPDATE: nunca se queda sin servicio ni con dos.
    UPDATE dbo.servicios_centro SET servicio_codigo = @servicio_codigo WHERE centro_id = @centro_id;

    -- 4. Todas sus unidades, activas o no: primero su línea de constancia y después el tipo (lo comprueba TR_units_service_type_guard).
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), unit.centro_id, unit.id,
           ISNULL((SELECT MAX(h.numero) FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK) WHERE h.unidad_id = unit.id), 0) + 1,
           @servicio_codigo, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora
      FROM dbo.unidades unit WITH (UPDLOCK, FORCESEEK) WHERE unit.centro_id = @centro_id;
    UPDATE dbo.unidades SET tipo_de_servicio = @servicio_codigo WHERE centro_id = @centro_id;

    -- 5. Una auditoría de la corrección, sin el tipo.
    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE_TYPE', @linea, N'CENTER_SERVICE_TYPE_CHANGE', @ahora);

    -- 6. Como en 0120: el horario de comunicados nunca cambiado pasa al inicial del servicio nuevo. Va después de cambiar la lista, que es lo que lee el procedimiento del horario inicial.
    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro_historial WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id)
    BEGIN
        DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @centro_id;
        EXEC dbo.fijar_horario_inicial_centro @centro_id;
    END;

    COMMIT TRANSACTION;
END;
GO

/* ---- 10. La constancia antigua se conserva y se cierra; la columna se retira ---- */

-- TR_tsc_valid leía la columna que se retira. La tabla ya no admite filas, ni siquiera del dueño (condición 8 del DPO); TR_tsc_immutable (0113) sigue impidiendo cambiarla o borrarla.
DROP TRIGGER dbo.TR_tsc_valid;
GO
CREATE TRIGGER dbo.TR_tsc_cerrada ON dbo.tipos_servicio_centro AFTER INSERT AS
    THROW 51191, 'CENTER_SERVICE_TYPE_HISTORY_CLOSED', 1;
GO

DROP TRIGGER dbo.TR_centers_service_type_guard;
ALTER TABLE dbo.centros DROP CONSTRAINT DF_centros_tipo_servicio, CK_centros_tipo_servicio;
GO
-- Con la columna se va su DENY de columna (0113).
ALTER TABLE dbo.centros DROP COLUMN tipo_de_servicio;
GO

/* ---- 11. Permisos mínimos de la aplicación (0091). La lectura es la de siempre (db_datareader; la seguridad por filas filtra las dos constancias). ---- */

DENY INSERT, UPDATE, DELETE ON dbo.servicios_centro TO residapp_aplicacion;
DENY INSERT, UPDATE, DELETE ON dbo.servicios_centro_constancia TO residapp_aplicacion;
GRANT INSERT ON dbo.tipos_servicio_unidad TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.tipos_servicio_unidad TO residapp_aplicacion;
DENY UPDATE (tipo_de_servicio) ON dbo.unidades TO residapp_aplicacion;
DENY INSERT ON dbo.tipos_servicio_centro TO residapp_aplicacion;
-- Solo el usuario de la aplicación los ejecuta: ni PUBLIC ni residapp_tareas.
GRANT EXECUTE ON OBJECT::dbo.fijar_servicio_inicial_centro TO residapp_aplicacion;
GRANT EXECUTE ON OBJECT::dbo.corregir_servicio_centro TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
