/*
 * 0130 — Regreso a casa del Centro de Día, fase 5d (ADR 0021; lectura de dpo-residapp en docs/privacidad/centro-de-dia-regreso-a-casa-lectura-dpo.md; decisiones de Orlando, 2026-12-11).
 * Solo esquema: ninguna pantalla lo usa todavía. Cuatro tablas y un procedimiento:
 *
 *   regreso_funcion_centro      El interruptor, por centro y por función (COMO_VUELVE y RESTRICCION_ENTREGA, independientes), apagado por defecto (sin fila = apagado). Patrón de
 *                               asistencia_centro (0115): una fila por CAMBIO, vale la de mayor numero. Encender COMO_VUELVE exige dos confirmaciones y RESTRICCION_ENTREGA, cuatro. De solo añadir.
 *   regreso_como_vuelve         Cómo vuelve a casa cada persona, por versión: TRANSPORTE_CENTRO, EMPRESA, FAMILIA o SOLO (se va sin acompañante). Ni dirección, ni hora, ni vehículo, ni ubicación;
 *                               sin «otro» y sin valor por defecto. Solo se escribe con la persona en una unidad de Centro de Día; solo vale lo guardado en la etapa de día actual (lo aplica la lectura).
 *                               De solo añadir.
 *   restriccion_entrega         Quién no puede llevarse a la persona, parte ESTRUCTURAL: una fila ALTA por entrada y una BAJA que la retira. Ningún dato del tercero: ni nombre, ni motivo, ni
 *                               parentesco. ALTA: Administración o Enfermería. BAJA: solo Administración (quitar una protección es lo peligroso). Hasta 5 ALTA vigentes por persona (valor propuesto,
 *                               sin validar por CJ). De solo añadir.
 *   restriccion_entrega_nombre  El nombre del tercero, aparte de la fila estructural (condición del DPO): una línea de hasta 60 caracteres, sin cifras ni signos que dejen colar un DNI, un teléfono o un
 *                               motivo. La aplicación inserta y lee; no puede cambiarla ni borrarla. Solo un procedimiento con permisos del dueño (suprimir_nombre_restriccion) puede borrar un nombre,
 *                               y deja la fila estructural intacta («nombre suprimido»): así se atiende una supresión o un bloqueo sin romper lo de solo añadir.
 *
 * Las cuentas son datos personales seudonimizados (como en 0115). Plazos de conservación: sin decidir (docs/privacidad/expurgo-y-supresion.md); la purga automática se construye antes del primer plazo.
 * Auditoría (en el código, no aquí): solo identificadores; nunca el nombre, el medio ni el número de entradas. Que la lista no se muestre al apagar la función, y la lectura auditada de los nombres,
 * las aplica la lectura de la aplicación.
 *
 * Además se amplía TR_units_estado (0127): con el interruptor de «Regreso a casa» encendido, el centro tampoco se queda sin ninguna unidad de Centro de Día activa.
 *
 * Códigos de error nuevos: 51217 REGRESO_CENTER_INVALID, 51218 REGRESO_RESIDENT_INVALID, 51219 REGRESO_NOT_IN_DAY_UNIT, 51220 REGRESO_SEQUENCE_INVALID, 51221 REGRESO_RESTRICTION_INVALID,
 * 51222 REGRESO_RESTRICTION_LIMIT, 51223 REGRESO_NAME_DUPLICATE, 51224 REGRESO_ERASE_FORBIDDEN, 51225 REGRESO_IMMUTABLE, 51226 REGRESO_NEEDS_DAY_UNIT.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID(N'dbo.fn_etapas_dia', N'IF') IS NULL OR OBJECT_ID(N'dbo.servicios_centro', N'U') IS NULL OR OBJECT_ID(N'dbo.asistencia_centro', N'U') IS NULL
    THROW 51217, 'REGRESO_CENTER_INVALID: faltan los scripts 0115 a 0127', 1;
GO

/* ---- El interruptor de cada función ---- */

CREATE TABLE dbo.regreso_funcion_centro (
    id                       UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_rfc PRIMARY KEY,
    centro_id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_rfc_centro REFERENCES dbo.centros(id),
    funcion_codigo           NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero                   INT NOT NULL,
    activa                   BIT NOT NULL,
    confirma_informada       BIT NOT NULL,
    confirma_eipd            BIT NOT NULL,
    confirma_autoridad       BIT NOT NULL,
    confirma_personal        BIT NOT NULL,
    cambiado_por_cuenta_id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_rfc_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil      NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en              DATETIME2(3) NOT NULL,
    CONSTRAINT CK_rfc_funcion CHECK (funcion_codigo IN (N'COMO_VUELVE', N'RESTRICCION_ENTREGA')),
    CONSTRAINT CK_rfc_numero CHECK (numero >= 1),
    CONSTRAINT CK_rfc_perfil CHECK (cambiado_por_perfil = 'ADMINISTRACION'),
    -- Encender COMO_VUELVE exige las dos primeras confirmaciones; RESTRICCION_ENTREGA, las cuatro. Las dos últimas no tienen sentido en COMO_VUELVE y van siempre a 0. Apagar no pide ninguna.
    CONSTRAINT CK_rfc_confirmaciones CHECK (
        (funcion_codigo = N'COMO_VUELVE' AND confirma_autoridad = 0 AND confirma_personal = 0 AND (activa = 0 OR (confirma_informada = 1 AND confirma_eipd = 1)))
        OR (funcion_codigo = N'RESTRICCION_ENTREGA' AND (activa = 0 OR (confirma_informada = 1 AND confirma_eipd = 1 AND confirma_autoridad = 1 AND confirma_personal = 1))))
);
CREATE UNIQUE INDEX UX_rfc_numero ON dbo.regreso_funcion_centro (centro_id, funcion_codigo, numero);
GO

/* ---- Cómo vuelve a casa cada persona ---- */

CREATE TABLE dbo.regreso_como_vuelve (
    id                       UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_rcv PRIMARY KEY,
    centro_id                UNIQUEIDENTIFIER NOT NULL,
    residente_id             UNIQUEIDENTIFIER NOT NULL,
    numero                   INT NOT NULL,
    medio_codigo             NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_por_cuenta_id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_rcv_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil      NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en              DATETIME2(3) NOT NULL,
    CONSTRAINT FK_rcv_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_rcv_numero CHECK (numero >= 1),
    CONSTRAINT CK_rcv_medio CHECK (medio_codigo IN (N'TRANSPORTE_CENTRO', N'EMPRESA', N'FAMILIA', N'SOLO')),
    CONSTRAINT CK_rcv_perfil CHECK (cambiado_por_perfil IN ('ADMINISTRACION', 'ENFERMERIA'))
);
CREATE UNIQUE INDEX UX_rcv_numero ON dbo.regreso_como_vuelve (centro_id, residente_id, numero);
GO

/* ---- Quién no puede llevarse a la persona: la parte estructural, sin ningún dato del tercero ---- */

CREATE TABLE dbo.restriccion_entrega (
    id                       UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_rre PRIMARY KEY,
    centro_id                UNIQUEIDENTIFIER NOT NULL,
    residente_id             UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo              NVARCHAR(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    restriccion_id           UNIQUEIDENTIFIER NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_rre_cuenta REFERENCES dbo.cuentas(id),
    registrado_por_perfil    NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en            DATETIME2(3) NOT NULL,
    CONSTRAINT FK_rre_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rre_restriccion FOREIGN KEY (restriccion_id) REFERENCES dbo.restriccion_entrega (id),
    CONSTRAINT CK_rre_tipo CHECK (tipo_codigo IN (N'ALTA', N'BAJA')),
    -- Una ALTA es su propia referencia y la anotan Administración o Enfermería; una BAJA remite a una ALTA y solo la hace Administración.
    CONSTRAINT CK_rre_forma CHECK (
        (tipo_codigo = N'ALTA' AND restriccion_id = id AND registrado_por_perfil IN ('ADMINISTRACION', 'ENFERMERIA'))
        OR (tipo_codigo = N'BAJA' AND restriccion_id <> id AND registrado_por_perfil = 'ADMINISTRACION'))
);
CREATE INDEX IX_rre_residente ON dbo.restriccion_entrega (centro_id, residente_id, restriccion_id);
-- Una BAJA por ALTA.
CREATE UNIQUE INDEX UX_rre_baja ON dbo.restriccion_entrega (restriccion_id) WHERE tipo_codigo = N'BAJA';
GO

/* ---- El nombre del tercero, aparte ---- */

CREATE TABLE dbo.restriccion_entrega_nombre (
    restriccion_id           UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_rrn PRIMARY KEY CONSTRAINT FK_rrn_restriccion REFERENCES dbo.restriccion_entrega(id),
    centro_id                UNIQUEIDENTIFIER NOT NULL,
    residente_id             UNIQUEIDENTIFIER NOT NULL,
    nombre                   NVARCHAR(60) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT FK_rrn_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    -- Una línea, de 2 a 60 caracteres, sin espacios al principio ni al final (SQL Server ignora los finales al comparar: de ahí DATALENGTH) y solo con letras (también con tilde, diéresis, ñ o ç), espacio, guion, apóstrofo, punto y punto medio (l·l):
    -- sin cifras ni más signos, para que no quepan un DNI, un teléfono ni un motivo.
    CONSTRAINT CK_rrn_nombre CHECK (
        LEN(nombre) >= 2 AND DATALENGTH(nombre) = DATALENGTH(LTRIM(RTRIM(nombre)))
        AND nombre NOT LIKE N'%[^-A-Za-zÀ-ÖØ-öø-ſ·''’ .]%')
);
GO

/* ---- Solo se añade ---- */

CREATE TRIGGER dbo.TR_rfc_immutable ON dbo.regreso_funcion_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_rcv_immutable ON dbo.regreso_como_vuelve INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_rre_immutable ON dbo.restriccion_entrega INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO
-- El nombre no se cambia nunca (para corregirlo: BAJA y una ALTA nueva). Se puede borrar, pero solo con suprimir_nombre_restriccion: la aplicación tiene DENY DELETE y no hay disparador de borrado.
CREATE TRIGGER dbo.TR_rrn_immutable ON dbo.restriccion_entrega_nombre INSTEAD OF UPDATE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO

/* ---- Las reglas de cada tabla ---- */

-- El interruptor: un centro con el servicio de Centro de Día; encender exige una unidad de día activa; la primera fila de cada función es un encendido y cada una cambia el valor de la anterior.
CREATE TRIGGER dbo.TR_rfc_reglas ON dbo.regreso_funcion_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                              WHERE u.centro_id = i.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA')))
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.regreso_funcion_centro previous WITH (FORCESEEK (UX_rfc_numero (centro_id, funcion_codigo, numero)))
                 ON previous.centro_id = i.centro_id AND previous.funcion_codigo = i.funcion_codigo AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51220, 'REGRESO_SEQUENCE_INVALID', 1;
END;
GO

-- Cómo vuelve: un centro con el servicio de Centro de Día, una persona activa y no suspendida que esté AHORA en una unidad de día (una etapa sin fin), y cada versión distinta de la anterior
-- salvo que la anterior sea de una etapa de día pasada (quien vuelve a la unidad de día no conserva lo de antes, y hay que poder guardarlo otra vez).
CREATE TRIGGER dbo.TR_rcv_reglas ON dbo.regreso_como_vuelve AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51218, 'REGRESO_RESIDENT_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51219, 'REGRESO_NOT_IN_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          LEFT JOIN dbo.regreso_como_vuelve previous WITH (FORCESEEK (UX_rcv_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.medio_codigo = i.medio_codigo AND CAST(CAST(previous.cambiado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio)))
        THROW 51220, 'REGRESO_SEQUENCE_INVALID', 1;
END;
GO

-- La restricción (parte estructural). Una ALTA exige un centro con el servicio de Centro de Día, una persona activa y no suspendida que esté AHORA en una unidad de día, y deja como máximo 5 ALTA
-- vigentes por persona (valor propuesto, sin validar por CJ). Una BAJA remite a una ALTA del mismo centro y persona, todavía sin BAJA; retirar una restricción es reducir datos y no exige nada
-- más (ni que la persona siga en la unidad de día ni que la función esté encendida: la aplicación lo decide).
CREATE TRIGGER dbo.TR_rre_reglas ON dbo.restriccion_entrega AFTER INSERT AS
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
                   AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega b WITH (READCOMMITTEDLOCK) WHERE b.restriccion_id = a.id AND b.tipo_codigo = N'BAJA')) > 5)
        THROW 51222, 'REGRESO_RESTRICTION_LIMIT', 1;
END;
GO

-- El nombre: remite a una ALTA del mismo centro y persona, y no repite el de otra ALTA vigente de esa persona (sin distinguir mayúsculas ni acentos).
CREATE TRIGGER dbo.TR_rrn_reglas ON dbo.restriccion_entrega_nombre AFTER INSERT AS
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
          JOIN dbo.restriccion_entrega_nombre other WITH (READCOMMITTEDLOCK) ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.restriccion_id <> i.restriccion_id
         WHERE other.nombre COLLATE Latin1_General_100_CI_AI = i.nombre COLLATE Latin1_General_100_CI_AI
           AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega baja WITH (READCOMMITTEDLOCK) WHERE baja.restriccion_id = other.restriccion_id AND baja.tipo_codigo = N'BAJA'))
        THROW 51223, 'REGRESO_NAME_DUPLICATE', 1;
END;
GO

/* ---- Con «Regreso a casa» encendido, el centro no se queda sin ninguna unidad de Centro de Día activa (como la asistencia, 0127). El cuerpo es el del 0127 más esa comprobación. ---- */

CREATE OR ALTER TRIGGER dbo.TR_units_estado ON dbo.unidades AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(estado) OR UPDATE(tipo_de_servicio))
        RETURN;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.estado = 'ACTIVE' AND d.estado <> 'ACTIVE'
           AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio))
        THROW 51206, 'UNIT_SERVICE_NOT_OFFERED', 1;
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT centro_id FROM inserted) tocado
         CROSS APPLY (SELECT TOP (1) sw.activa FROM dbo.asistencia_centro sw WITH (READCOMMITTEDLOCK) WHERE sw.centro_id = tocado.centro_id ORDER BY sw.numero DESC) interruptor
         WHERE interruptor.activa = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                            WHERE u.centro_id = tocado.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA'))
        THROW 51208, 'ATTENDANCE_NEEDS_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT centro_id FROM inserted) tocado
          JOIN (SELECT DISTINCT centro_id, funcion_codigo FROM dbo.regreso_funcion_centro WITH (READCOMMITTEDLOCK)) funcion ON funcion.centro_id = tocado.centro_id
         CROSS APPLY (SELECT TOP (1) sw.activa FROM dbo.regreso_funcion_centro sw WITH (READCOMMITTEDLOCK)
                       WHERE sw.centro_id = funcion.centro_id AND sw.funcion_codigo = funcion.funcion_codigo ORDER BY sw.numero DESC) interruptor
         WHERE interruptor.activa = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                            WHERE u.centro_id = tocado.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA'))
        THROW 51226, 'REGRESO_NEEDS_DAY_UNIT', 1;
END;
GO

/* ---- Suprimir el nombre de un tercero: lo único que puede borrar una fila de restriccion_entrega_nombre ---- */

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
    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'ADMINISTRACION', @centro_id, @residente_id, N'DELIVERY_RESTRICTION', @restriccion_id, N'DELIVERY_RESTRICTION_ERASE', SYSUTCDATETIME());

    COMMIT TRANSACTION;
END;
GO

/* ---- Seguridad por filas por centro, con el mismo predicado que el resto ---- */

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_funcion_centro,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_funcion_centro AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_funcion_centro AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_como_vuelve,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_como_vuelve AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.regreso_como_vuelve AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega_nombre,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega_nombre AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.restriccion_entrega_nombre AFTER UPDATE;
GO

/* ---- Permisos mínimos del usuario de la aplicación (0091): las filas solo se insertan; nada para residapp_tareas ---- */

GRANT INSERT ON dbo.regreso_funcion_centro TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.regreso_funcion_centro TO residapp_aplicacion;
GRANT INSERT ON dbo.regreso_como_vuelve TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.regreso_como_vuelve TO residapp_aplicacion;
GRANT INSERT ON dbo.restriccion_entrega TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.restriccion_entrega TO residapp_aplicacion;
GRANT INSERT ON dbo.restriccion_entrega_nombre TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.restriccion_entrega_nombre TO residapp_aplicacion;
-- Solo el usuario de la aplicación lo ejecuta: ni PUBLIC ni residapp_tareas.
GRANT EXECUTE ON OBJECT::dbo.suprimir_nombre_restriccion TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
