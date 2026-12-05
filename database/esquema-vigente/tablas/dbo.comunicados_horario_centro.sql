-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicados_horario_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hora_publicacion TIME(0) NOT NULL,
    margen_minutos INT NOT NULL,
    resumen_frecuencia_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_chc_resumen DEFAULT ('SEMANAL'),
    servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_chc PRIMARY KEY CLUSTERED (centro_id, servicio_codigo),
    CONSTRAINT FK_chc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_chc_margen CHECK ([margen_minutos]>=(0) AND [margen_minutos]<=(1440)),
    CONSTRAINT CK_chc_resumen CHECK ([resumen_frecuencia_codigo]='DIARIA' OR [resumen_frecuencia_codigo]='SEMANAL'),
    CONSTRAINT CK_chc_servicio CHECK (([servicio_codigo]=N'CENTRO_DE_DIA' OR [servicio_codigo]=N'RESIDENCIA') AND datalength([servicio_codigo])=(2)*len([servicio_codigo]))
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro;
GO

/* Solo se escribe el horario de un servicio vigente del centro (condición 6.9.5), y la frecuencia del resumen es una por centro: todas sus filas la comparten (CJ, tercera tanda, 1.2). La fila de un
   servicio dado de baja se conserva, por si vuelve; no se puede volver a escribir mientras no sea vigente. */
CREATE TRIGGER dbo.TR_chc_reglas ON dbo.comunicados_horario_centro AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo))
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
    -- Entre los servicios vigentes: la fila conservada de uno dado de baja no cuenta (al volver, fijar_horario_inicial_centro la iguala).
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT centro_id FROM inserted) tocado
         WHERE (SELECT COUNT(DISTINCT h.resumen_frecuencia_codigo)
                  FROM dbo.comunicados_horario_centro h WITH (READCOMMITTEDLOCK, FORCESEEK)
                  JOIN dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) ON s.centro_id = h.centro_id AND s.servicio_codigo = h.servicio_codigo
                 WHERE h.centro_id = tocado.centro_id) > 1)
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
END;
GO
