-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.seguimientos (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    fecha_prevista DATE NULL,
    criterio NVARCHAR(1000) NULL,
    indicaciones_continuidad NVARCHAR(2000) NULL,
    iniciado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    iniciado_en DATETIME2(3) NOT NULL,
    hora_prevista TIME(0) NULL,
    CONSTRAINT PK_seg PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_seg_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_seg_iniciado_por FOREIGN KEY (iniciado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_seg_hora CHECK ([hora_prevista] IS NULL OR [fecha_prevista] IS NOT NULL),
    CONSTRAINT CK_seg_plan CHECK ([fecha_prevista] IS NOT NULL OR len(ltrim(rtrim(isnull([criterio],''))))>(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_seg_centro ON dbo.seguimientos (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_seg_evento ON dbo.seguimientos (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimientos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimientos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.seguimientos;
GO

CREATE TRIGGER dbo.TR_seg_immutable ON dbo.seguimientos INSTEAD OF UPDATE, DELETE AS
    THROW 50316, 'FOLLOW_UP_IMMUTABLE', 1;
GO
