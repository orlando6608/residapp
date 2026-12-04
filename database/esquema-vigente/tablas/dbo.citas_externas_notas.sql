-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_notas (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cita_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    retirada BIT NOT NULL CONSTRAINT DF_cextn_retirada DEFAULT ((0)),
    resultado_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    texto NVARCHAR(150) NULL,
    siguiente_fecha DATE NULL,
    siguiente_meses TINYINT NULL,
    motivo_retirada_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    actor_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actor_perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    operacion_id UNIQUEIDENTIFIER NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cext_notas PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextn_cita FOREIGN KEY (centro_id, cita_id, residente_id) REFERENCES dbo.citas_externas (centro_id, id, residente_id),
    CONSTRAINT FK_cextn_cuenta FOREIGN KEY (actor_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cextn_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_cextn_motivo_retirada CHECK ([motivo_retirada_codigo] IS NULL OR ([motivo_retirada_codigo]='OTRO' OR [motivo_retirada_codigo]='DATOS_DE_OTRA_PERSONA' OR [motivo_retirada_codigo]='ERROR_DE_REGISTRO')),
    CONSTRAINT CK_cextn_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_cextn_perfil CHECK ([actor_perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_cextn_resultado CHECK ([resultado_codigo] IS NULL OR ([resultado_codigo]='OTRA' OR [resultado_codigo]='TRASLADO' OR [resultado_codigo]='CAMBIO_PAUTA' OR [resultado_codigo]='PENDIENTE_INFORME' OR [resultado_codigo]='NUEVA_CITA' OR [resultado_codigo]='SIN_CAMBIOS')),
    CONSTRAINT CK_cextn_retirada CHECK ([retirada]=(1) AND [resultado_codigo] IS NULL AND [texto] IS NULL AND [siguiente_fecha] IS NULL AND [siguiente_meses] IS NULL AND [motivo_retirada_codigo] IS NOT NULL OR [retirada]=(0) AND [resultado_codigo] IS NOT NULL AND [motivo_retirada_codigo] IS NULL),
    CONSTRAINT CK_cextn_siguiente_excluyente CHECK ([siguiente_fecha] IS NULL OR [siguiente_meses] IS NULL),
    CONSTRAINT CK_cextn_siguiente_meses CHECK ([siguiente_meses] IS NULL OR [siguiente_meses]>=(1) AND [siguiente_meses]<=(36)),
    CONSTRAINT CK_cextn_texto CHECK ([texto] IS NULL OR len(ltrim(rtrim([texto])))>(0) AND charindex(nchar((10)),[texto])=(0) AND charindex(nchar((13)),[texto])=(0) AND charindex(nchar((9)),[texto])=(0) AND charindex(nchar((11)),[texto])=(0) AND charindex(nchar((12)),[texto])=(0) AND charindex(nchar((133)),[texto])=(0) AND charindex(nchar((8232)),[texto])=(0) AND charindex(nchar((8233)),[texto])=(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextn_numero ON dbo.citas_externas_notas (cita_id, numero);
CREATE UNIQUE NONCLUSTERED INDEX UX_cextn_operacion ON dbo.citas_externas_notas (actor_cuenta_id, operacion_id) WHERE ([operacion_id] IS NOT NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_notas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_notas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_notas;
GO

/* Ni se edita ni se borra: cada cambio es una versión nueva. */
CREATE TRIGGER dbo.TR_cextn_immutable ON dbo.citas_externas_notas INSTEAD OF UPDATE, DELETE AS
    THROW 50936, 'EXTERNAL_APPOINTMENT_NOTE_IMMUTABLE', 1;
GO

/* Lo que la base garantiza de cada versión nueva: la cita está realizada; los números son correlativos desde 1; la primera no es una retirada y no hay dos retiradas seguidas;
   la siguiente cita prevista es posterior al día de la cita. Quién puede escribir y si el residente está de baja lo comprueba el caso de uso, porque la base no conoce las unidades. */
CREATE TRIGGER dbo.TR_cextn_reglas ON dbo.citas_externas_notas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.citas_externas c WITH (FORCESEEK)
                            WHERE c.id = i.cita_id AND c.centro_id = i.centro_id AND c.estado_codigo = 'REALIZADA'
                              AND (i.siguiente_fecha IS NULL OR i.siguiente_fecha > c.fecha))
            OR i.numero <> 1 + (SELECT COUNT(*) FROM dbo.citas_externas_notas n WITH (FORCESEEK) WHERE n.cita_id = i.cita_id AND n.numero < i.numero)
            OR (i.retirada = 1 AND (i.numero = 1 OR EXISTS (SELECT 1 FROM dbo.citas_externas_notas p WITH (FORCESEEK)
                                                             WHERE p.cita_id = i.cita_id AND p.numero = i.numero - 1 AND p.retirada = 1))))
        THROW 50937, 'EXTERNAL_APPOINTMENT_NOTE_INVALID', 1;
END;
GO
