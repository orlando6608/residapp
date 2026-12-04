-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.escalados_medicina (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    motivo NVARCHAR(2000) NOT NULL,
    escalado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    escalado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_esc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_esc_escalado_por FOREIGN KEY (escalado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_esc_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_esc_motivo CHECK (len(ltrim(rtrim([motivo])))>(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_esc_evento ON dbo.escalados_medicina (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.escalados_medicina AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.escalados_medicina AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.escalados_medicina;
GO

CREATE TRIGGER dbo.TR_esc_immutable ON dbo.escalados_medicina INSTEAD OF UPDATE, DELETE AS
    THROW 50318, 'CLINICAL_EVENT_ESCALATION_IMMUTABLE', 1;
GO
