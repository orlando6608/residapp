-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicaciones_familiares_correcciones (
    id UNIQUEIDENTIFIER NOT NULL,
    comunicacion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NOT NULL,
    corregida_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    corregida_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cfc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cfc_comunicacion FOREIGN KEY (comunicacion_id, centro_id) REFERENCES dbo.comunicaciones_familiares (id, centro_id),
    CONSTRAINT FK_cfc_cuenta FOREIGN KEY (corregida_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cfc_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_cfc_texto CHECK (len(ltrim(rtrim([texto])))>(0)),
    CONSTRAINT CK_cfc_tipo CHECK ([tipo_codigo]='RELEVANTE' OR [tipo_codigo]='ORDINARIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cfc_numero ON dbo.comunicaciones_familiares_correcciones (comunicacion_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correcciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correcciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correcciones;
GO

CREATE TRIGGER dbo.TR_cfc_immutable ON dbo.comunicaciones_familiares_correcciones INSTEAD OF UPDATE, DELETE AS
    THROW 50490, 'FAMILY_COMMUNICATION_CORRECTION_IMMUTABLE', 1;
GO

/* La primera corrección es la número 1 y cada una sigue a la anterior; el residente es el del comunicado; no se corrige tras la publicación anticipada ni a un residente suspendido. */
CREATE TRIGGER dbo.TR_cfc_valid ON dbo.comunicaciones_familiares_correcciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares_correcciones previous WITH (FORCESEEK (UX_cfc_numero (comunicacion_id, numero)))
                 ON previous.comunicacion_id = i.comunicacion_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND previous.id IS NULL)
        THROW 50491, 'FAMILY_COMMUNICATION_CORRECTION_SEQUENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.comunicaciones_familiares_publicacion_anticipada early ON early.comunicacion_id = i.comunicacion_id)
        THROW 50492, 'FAMILY_COMMUNICATION_CORRECTION_CLOSED', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares family ON family.id = i.comunicacion_id AND family.residente_id = i.residente_id
         WHERE family.id IS NULL)
        THROW 50493, 'FAMILY_COMMUNICATION_CORRECTION_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50494, 'RESIDENT_SUSPENDED', 1;
END;
GO
