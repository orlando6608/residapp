-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.fichas_antecedentes_elementos (
    id UNIQUEIDENTIFIER NOT NULL,
    version_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    posicion SMALLINT NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nombre NVARCHAR(200) NOT NULL,
    reaccion NVARCHAR(200) NULL,
    anio SMALLINT NULL,
    dosis NVARCHAR(50) NULL,
    pauta NVARCHAR(100) NULL,
    CONSTRAINT PK_fae PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_fae_version FOREIGN KEY (version_id, residente_id, centro_id) REFERENCES dbo.fichas_antecedentes_versiones (id, residente_id, centro_id),
    CONSTRAINT CK_fae_anio CHECK ([anio] IS NULL OR ([tipo_codigo]='INTERVENCION' OR [tipo_codigo]='ENFERMEDAD') AND ([anio]>=(1900) AND [anio]<=(2200))),
    CONSTRAINT CK_fae_intolerancia_reaccion CHECK ([tipo_codigo]<>'INTOLERANCIA' OR [reaccion] IS NOT NULL),
    CONSTRAINT CK_fae_medicamento CHECK ([tipo_codigo]<>'MEDICAMENTO' AND [dosis] IS NULL AND [pauta] IS NULL OR [tipo_codigo]='MEDICAMENTO' AND [dosis] IS NOT NULL AND [pauta] IS NOT NULL AND len(ltrim(rtrim([dosis])))>(0) AND len(ltrim(rtrim([pauta])))>(0) AND len([nombre])<=(100) AND len([dosis])<=(50) AND len([pauta])<=(100) AND NOT [nombre] like ('%'+char((10)))+'%' AND NOT [nombre] like ('%'+char((13)))+'%' AND NOT [dosis] like ('%'+char((10)))+'%' AND NOT [dosis] like ('%'+char((13)))+'%' AND NOT [pauta] like ('%'+char((10)))+'%' AND NOT [pauta] like ('%'+char((13)))+'%'),
    CONSTRAINT CK_fae_nombre CHECK (len(ltrim(rtrim([nombre])))>(0)),
    CONSTRAINT CK_fae_nombre_enfermedad CHECK (NOT ([tipo_codigo]='INTERVENCION' OR [tipo_codigo]='ENFERMEDAD') OR len([nombre])<=(100) AND NOT [nombre] like ('%'+char((10)))+'%' AND NOT [nombre] like ('%'+char((13)))+'%'),
    CONSTRAINT CK_fae_posicion CHECK ([posicion]>=(1) AND [posicion]<=(100)),
    CONSTRAINT CK_fae_reaccion CHECK ([reaccion] IS NULL OR len(ltrim(rtrim([reaccion])))>(0)),
    CONSTRAINT CK_fae_reaccion_tipo CHECK ([reaccion] IS NULL OR ([tipo_codigo]='INTOLERANCIA' OR [tipo_codigo]='ALERGIA')),
    CONSTRAINT CK_fae_tipo CHECK ([tipo_codigo]='MEDICAMENTO' OR [tipo_codigo]='INTERVENCION' OR [tipo_codigo]='ENFERMEDAD' OR [tipo_codigo]='INTOLERANCIA' OR [tipo_codigo]='ALERGIA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_fae_posicion ON dbo.fichas_antecedentes_elementos (version_id, posicion);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_elementos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_elementos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fichas_antecedentes_elementos;
GO

-- Al insertar un elemento, además de lo de 0094 y 0096, el tipo debe ser el de su apartado y el apartado MEDICACION solo admite elementos si es CON_ENTRADAS.
-- La búsqueda de la versión lleva FORCESEEK (como los disparadores de 0056): sin él, con pocas filas (una BD recién creada, como la del CI) el plan recorre toda la clave primaria y dos
-- guardados de residentes distintos a la vez, cada uno con su versión recién insertada sin confirmar, se esperan entre sí (error 1205).
CREATE TRIGGER dbo.TR_fae_coherence ON dbo.fichas_antecedentes_elementos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.fichas_antecedentes_versiones v WITH (FORCESEEK) ON v.id = i.version_id
         WHERE v.transaccion_id <> CURRENT_TRANSACTION_ID()
            OR i.posicion > v.numero_elementos
            OR (i.tipo_codigo = 'ALERGIA' AND v.estado_codigo <> 'CON_ENTRADAS')
            OR (v.apartado_codigo = 'ALERGIAS' AND i.tipo_codigo NOT IN ('ALERGIA', 'INTOLERANCIA'))
            OR (v.apartado_codigo = 'ENFERMEDADES' AND (i.tipo_codigo NOT IN ('ENFERMEDAD', 'INTERVENCION') OR v.estado_codigo <> 'CON_ENTRADAS'))
            OR (v.apartado_codigo = 'MEDICACION' AND (i.tipo_codigo <> 'MEDICAMENTO' OR v.estado_codigo <> 'CON_ENTRADAS'))
            OR (i.anio IS NOT NULL AND i.anio > YEAR(DATEADD(DAY, 1, SYSUTCDATETIME()))))
        THROW 50922, 'HEALTH_BACKGROUND_ELEMENT_INCOHERENT', 1;
END;
GO

CREATE TRIGGER dbo.TR_fae_immutable ON dbo.fichas_antecedentes_elementos INSTEAD OF UPDATE, DELETE AS
    THROW 50921, 'HEALTH_BACKGROUND_IMMUTABLE', 1;
GO
