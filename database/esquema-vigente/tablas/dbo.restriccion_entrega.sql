-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.restriccion_entrega (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    restriccion_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_rre PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rre_cuenta FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rre_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rre_restriccion FOREIGN KEY (restriccion_id) REFERENCES dbo.restriccion_entrega (id),
    CONSTRAINT CK_rre_forma CHECK ([tipo_codigo]=N'ALTA' AND [restriccion_id]=[id] AND ([registrado_por_perfil]='ENFERMERIA' OR [registrado_por_perfil]='ADMINISTRACION') OR [tipo_codigo]=N'BAJA' AND [restriccion_id]<>[id] AND [registrado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_rre_tipo CHECK ([tipo_codigo]=N'BAJA' OR [tipo_codigo]=N'ALTA')
);
GO
CREATE NONCLUSTERED INDEX IX_rre_residente ON dbo.restriccion_entrega (centro_id, residente_id, restriccion_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_rre_baja ON dbo.restriccion_entrega (restriccion_id) WHERE ([tipo_codigo]=N'BAJA');
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.restriccion_entrega;
GO
CREATE TRIGGER dbo.TR_rre_immutable ON dbo.restriccion_entrega INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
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
                   AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega b WITH (READCOMMITTEDLOCK, FORCESEEK (UX_rre_baja (restriccion_id))) WHERE b.restriccion_id = a.id AND b.tipo_codigo = N'BAJA')) > 5)
        THROW 51222, 'REGRESO_RESTRICTION_LIMIT', 1;
END;
GO
