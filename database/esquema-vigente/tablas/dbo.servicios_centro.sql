-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.servicios_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_servicios_centro PRIMARY KEY CLUSTERED (centro_id, servicio_codigo),
    CONSTRAINT FK_sc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_sc_servicio CHECK (([servicio_codigo]=N'CENTRO_DE_DIA' OR [servicio_codigo]=N'RESIDENCIA') AND datalength([servicio_codigo])=(2)*len([servicio_codigo]))
);
GO

/* Las reglas de la lista. El centro de una fila no cambia y el reservado no tiene servicios. Cada centro tocado se queda con un servicio: ninguno sin servicio y, HASTA EL 0127, no más de uno (por
   eso la corrección cambia la fila con un solo UPDATE). Se lee con bloqueo: dos altas a la vez del mismo centro no se ven la una a la otra con aislamiento por versiones. Y buscando solo las filas
   del centro (FORCESEEK): recorriendo la tabla, dos altas de centros distintos a la vez esperaban cada una la fila nueva de la otra (interbloqueo).
   Defensa en profundidad, como TR_centers_service_type_guard (0113) con la columna que se retira: ni siendo dueño cambia la lista sin su constancia. Cada servicio que entra o sale tiene que
   quedar como dice su última línea, y si esa línea es una corrección de error de alta, el centro no puede tener personas. Al cambiar o quitar una fila, la línea es obligatoria; una fila nueva sin
   ninguna línea es la de un centro creado a mano (datos de prueba), igual que un centro anterior al script. */
CREATE TRIGGER dbo.TR_sc_reglas ON dbo.servicios_centro AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
       AND (EXISTS (SELECT centro_id FROM inserted EXCEPT SELECT centro_id FROM deleted) OR EXISTS (SELECT centro_id FROM deleted EXCEPT SELECT centro_id FROM inserted))
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM (SELECT centro_id FROM inserted UNION SELECT centro_id FROM deleted) tocado
         WHERE (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = tocado.centro_id) <> 1)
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
    IF EXISTS (SELECT 1 FROM @cambios WHERE ultima_vigente <> esta OR (ultima_vigente IS NULL AND EXISTS (SELECT 1 FROM deleted)))
        THROW 51134, 'CENTER_SERVICE_TYPE_HISTORY_MISSING', 1;
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_motivo = N'ERROR_DE_ALTA'
           AND (EXISTS (SELECT 1 FROM dbo.residentes r WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE r.centro_id = c.centro_id)
                OR EXISTS (SELECT 1 FROM dbo.familiares f WITH (READCOMMITTEDLOCK) WHERE f.centro_id = c.centro_id)))
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
END;
GO
