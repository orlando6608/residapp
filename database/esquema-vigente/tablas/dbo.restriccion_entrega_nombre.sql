-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.restriccion_entrega_nombre (
    restriccion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    nombre NVARCHAR(60) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_rrn PRIMARY KEY CLUSTERED (restriccion_id),
    CONSTRAINT FK_rrn_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rrn_restriccion FOREIGN KEY (restriccion_id) REFERENCES dbo.restriccion_entrega (id),
    CONSTRAINT CK_rrn_nombre CHECK (len([nombre])>=(2) AND datalength([nombre])=datalength(ltrim(rtrim([nombre]))) AND NOT [nombre] like N'%[^-A-Za-zÀ-ÖØ-öø-ſ·''’ .]%')
);
GO
CREATE NONCLUSTERED INDEX IX_rrn_residente ON dbo.restriccion_entrega_nombre (centro_id, residente_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega_nombre AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega_nombre AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega_nombre;
GO
-- El nombre no se cambia nunca (para corregirlo: BAJA y una ALTA nueva). Se puede borrar, pero solo con suprimir_nombre_restriccion: la aplicación tiene DENY DELETE y no hay disparador de borrado.
CREATE TRIGGER dbo.TR_rrn_immutable ON dbo.restriccion_entrega_nombre INSTEAD OF UPDATE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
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
          JOIN dbo.restriccion_entrega_nombre other WITH (READCOMMITTEDLOCK, FORCESEEK (IX_rrn_residente (centro_id, residente_id))) ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.restriccion_id <> i.restriccion_id
         WHERE other.nombre COLLATE Latin1_General_100_CI_AI = i.nombre COLLATE Latin1_General_100_CI_AI
           AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega baja WITH (READCOMMITTEDLOCK, FORCESEEK (UX_rre_baja (restriccion_id))) WHERE baja.restriccion_id = other.restriccion_id AND baja.tipo_codigo = N'BAJA'))
        THROW 51223, 'REGRESO_NAME_DUPLICATE', 1;
END;
GO
