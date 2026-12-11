-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.unidades (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    edificio_id UNIQUEIDENTIFIER NULL,
    planta_id UNIQUEIDENTIFIER NULL,
    codigo NVARCHAR(64) NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_units_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    tipo_de_servicio NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_units PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_units_building FOREIGN KEY (centro_id, edificio_id) REFERENCES dbo.edificios (centro_id, id),
    CONSTRAINT FK_units_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_units_floor FOREIGN KEY (centro_id, edificio_id, planta_id) REFERENCES dbo.plantas (centro_id, edificio_id, id),
    CONSTRAINT CK_units_floor_requires_building CHECK ([planta_id] IS NULL OR [edificio_id] IS NOT NULL),
    CONSTRAINT CK_units_service_type CHECK (([tipo_de_servicio]=N'CENTRO_DE_DIA' OR [tipo_de_servicio]=N'RESIDENCIA') AND datalength([tipo_de_servicio])=(2)*len([tipo_de_servicio])),
    CONSTRAINT CK_units_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_units_center_code ON dbo.unidades (centro_id, codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_units_center_id ON dbo.unidades (centro_id, id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.unidades AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_unidad_escribe]([centro_id])) ON dbo.unidades AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.unidades;
GO

/* ---- Con «Regreso a casa» encendido, el centro no se queda sin ninguna unidad de Centro de Día activa (como la asistencia, 0127). El cuerpo es el del 0127 más esa comprobación. ---- */

CREATE   TRIGGER dbo.TR_units_estado ON dbo.unidades AFTER UPDATE AS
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
CREATE TRIGGER dbo.TR_units_guard ON dbo.unidades AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.creado_en <> d.creado_en
            OR i.codigo COLLATE Latin1_General_100_BIN2 <> d.codigo COLLATE Latin1_General_100_BIN2)
        THROW 50430, 'UNIT_IMMUTABLE_FIELD', 1;
END;
GO
CREATE TRIGGER dbo.TR_units_no_delete ON dbo.unidades INSTEAD OF DELETE AS
    THROW 50431, 'UNIT_DELETE_FORBIDDEN', 1;
GO

/* ---- 4. Las unidades ---- */

/* Al crearla, el tipo es un servicio del centro; en un centro con más de un servicio solo la crea un procedimiento con permisos del dueño (crear_unidad_plataforma; ADR 0020, punto 4). La lista se lee
   con bloqueo: una baja de servicio o una corrección a la vez esperan. */
CREATE   TRIGGER dbo.TR_units_service_type ON dbo.unidades AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio))
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0
       AND EXISTS (SELECT 1 FROM inserted i WHERE (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) > 1)
        THROW 51205, 'UNIT_CREATE_PLATFORM_ONLY', 1;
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
