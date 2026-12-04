-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

-- 2. Los plazos iniciales de un centro nuevo.
CREATE PROCEDURE dbo.fijar_plazos_iniciales_centro
    @centro_id UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51160, 'PROCESS_DEADLINES_INITIAL_FORBIDDEN', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51161, 'PROCESS_DEADLINES_INITIAL_CENTER_INVALID', 1;

    INSERT INTO dbo.plazos_hitos_centro (centro_id, hito_codigo, plazo_minutos, plazo_prioritario_minutos)
    SELECT @centro_id, p.hito_codigo, p.plazo_minutos, p.plazo_prioritario_minutos
      FROM (VALUES
            (N'VALORACION_ENFERMERIA',    480, 30),
            (N'VALORACION_MEDICA',       1440, 30),
            (N'RECEPCION_TRANSFERENCIA',  480, 30),
            (N'INFORME_DERIVACION',        30, 30),
            (N'LLAMADA_FAMILIA',           60, 30),
            (N'LECTURA_INDICACION',       480, 30),
            (N'REALIZACION_INDICACION',   480, 30)) p (hito_codigo, plazo_minutos, plazo_prioritario_minutos)
     WHERE NOT EXISTS (SELECT 1 FROM dbo.plazos_hitos_centro f WHERE f.centro_id = @centro_id AND f.hito_codigo = p.hito_codigo);
END;
GO
