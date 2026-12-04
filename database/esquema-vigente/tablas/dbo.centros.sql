-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.centros (
    id UNIQUEIDENTIFIER NOT NULL,
    codigo NVARCHAR(64) NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_centers_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    tipo_de_servicio NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_centros_tipo_servicio DEFAULT (N'RESIDENCIA'),
    CONSTRAINT PK_centers PRIMARY KEY CLUSTERED (id),
    CONSTRAINT CK_centers_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE'),
    CONSTRAINT CK_centros_tipo_servicio CHECK ([tipo_de_servicio]=N'CENTRO_DE_DIA' OR [tipo_de_servicio]=N'RESIDENCIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_centers_code ON dbo.centros (codigo);
GO
/*
 * El código de un centro no cambia nunca (paralelo a TR_units_guard, 0025, para las unidades). Hasta ahora solo era una
 * convención de la aplicación: ninguna pantalla ni caso de uso lo cambia (el único UPDATE sobre dbo.centros es el nombre,
 * «Nombre y logo del centro»), pero la base no lo impedía.
 *
 * El código es un identificador técnico de la organización (no identifica a ninguna persona): lo escriben las semillas y los
 * scripts de operaciones, y la aplicación lo muestra en «Centros» y en el detalle del centro. Desde que la aplicación lo genera
 * a partir del nombre (alta de centro), una errata del nombre se hereda en el código; por eso conviene que no se pueda
 * reescribir por debajo sin dejar rastro.
 *
 * Solo protege el código. El nombre visible, el estado y lo demás siguen igual, y no se bloquea el borrado (la aplicación no
 * borra centros: ADR 0006).
 *
 * La comparación es binaria (Latin1_General_100_BIN2): la columna es insensible a mayúsculas, así que sin ella cambiar «abc» por
 * «ABC» no se detectaría.
 */

CREATE TRIGGER dbo.TR_centers_guard ON dbo.centros AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.codigo COLLATE Latin1_General_100_BIN2 <> d.codigo COLLATE Latin1_General_100_BIN2)
        THROW 50432, 'CENTER_IMMUTABLE_FIELD', 1;
END;
GO

/* 4. Defensa en profundidad: si alguien con permisos de dueño actualiza la columna a mano, el cambio solo pasa si hay una fila de constancia con ese tipo como la última y si el centro está vacío.
   Se compara en binario (las columnas lo son). Lee a las personas con READCOMMITTEDLOCK, como el procedimiento: con aislamiento por versiones (el de Azure SQL) una lectura normal no vería un alta a
   medias. No se toca TR_centers_guard (0095). */
CREATE TRIGGER dbo.TR_centers_service_type_guard ON dbo.centros AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT UPDATE(tipo_de_servicio)
        RETURN;
    IF NOT EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id WHERE i.tipo_de_servicio <> d.tipo_de_servicio)
        RETURN;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id WHERE i.tipo_de_servicio <> d.tipo_de_servicio AND i.codigo = N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.tipo_de_servicio <> d.tipo_de_servicio
           AND NOT EXISTS (
               SELECT 1 FROM dbo.tipos_servicio_centro h
                WHERE h.centro_id = i.id AND h.tipo_codigo = i.tipo_de_servicio
                  AND h.numero = (SELECT MAX(x.numero) FROM dbo.tipos_servicio_centro x WHERE x.centro_id = i.id)))
        THROW 51134, 'CENTER_SERVICE_TYPE_HISTORY_MISSING', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.tipo_de_servicio <> d.tipo_de_servicio
           AND (EXISTS (SELECT 1 FROM dbo.residentes r WITH (READCOMMITTEDLOCK) WHERE r.centro_id = i.id)
                OR EXISTS (SELECT 1 FROM dbo.familiares f WITH (READCOMMITTEDLOCK) WHERE f.centro_id = i.id)))
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
END;
GO
