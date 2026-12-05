-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.servicios_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_servicios_centro PRIMARY KEY CLUSTERED (centro_id, servicio_codigo),
    CONSTRAINT FK_sc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_sc_servicio CHECK (([servicio_codigo]=N'CENTRO_DE_DIA' OR [servicio_codigo]=N'RESIDENCIA') AND datalength([servicio_codigo])=(2)*len([servicio_codigo]))
);
GO

/* ---- 3. La lista de servicios: al menos uno y ninguno quitado con una unidad activa de él ---- */

CREATE   TRIGGER dbo.TR_sc_reglas ON dbo.servicios_centro AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
       AND (EXISTS (SELECT centro_id FROM inserted EXCEPT SELECT centro_id FROM deleted) OR EXISTS (SELECT centro_id FROM deleted EXCEPT SELECT centro_id FROM inserted))
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    -- Ningún centro tocado se queda sin servicio (desde el 0127 puede tener más de uno).
    IF EXISTS (
        SELECT 1 FROM (SELECT centro_id FROM inserted UNION SELECT centro_id FROM deleted) tocado
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = tocado.centro_id))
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
    -- La última línea de constancia de cada servicio que entra o sale coincide con el cambio. Sin ninguna línea solo entra el único servicio de un centro (como en el 0126, la forma de un centro anterior
    -- a la constancia); un segundo servicio sin la suya, no: hasta el 0127 lo impedía «exactamente uno» y ahora lo impide esto (condición 6.6.4 del DPO).
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_vigente <> c.esta
            OR (c.ultima_vigente IS NULL
                AND (EXISTS (SELECT 1 FROM deleted)
                     OR (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = c.centro_id) > 1)))
        THROW 51134, 'CENTER_SERVICE_TYPE_HISTORY_MISSING', 1;
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_motivo = N'ERROR_DE_ALTA'
           AND (EXISTS (SELECT 1 FROM dbo.residentes r WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE r.centro_id = c.centro_id)
                OR EXISTS (SELECT 1 FROM dbo.familiares f WITH (READCOMMITTEDLOCK) WHERE f.centro_id = c.centro_id)))
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
    -- Un servicio que sale no deja ninguna unidad activa de él (ADR 0020, punto 3; condición 6.6.1 del DPO: ni siendo dueño). Salvo en la corrección de un error de alta (centro sin personas), que
    -- cambia justo después, en la misma transacción, el tipo de todas sus unidades: no pueden tomar el servicio nuevo antes de que esté en la lista.
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.esta = 0 AND ISNULL(c.ultima_motivo, N'') <> N'ERROR_DE_ALTA'
           AND EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                        WHERE u.centro_id = c.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = c.servicio_codigo))
        THROW 51203, 'CENTER_SERVICE_HAS_UNITS', 1;
END;
GO
