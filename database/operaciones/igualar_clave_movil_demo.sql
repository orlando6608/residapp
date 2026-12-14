/*
 * Centro de demostración (database/seed/demostracion.sql): el personal de la demostración usa la misma clave del código del móvil que
 * demo-administracion, para que Orlando tenga una sola entrada en su aplicación de autenticación. Excepción de Orlando (2026-12-14), como la
 * del juego de CJ: solo Azure dev y datos ficticios. Solo cambia cuentas «demo-» con algún ámbito en el centro DEMOSTRACION que ya tienen el
 * código del móvil activo; nunca otra cuenta.
 *
 * No es un script de esquema: no lo ejecuta aplicar-scripts.sh. Se ejecuta a mano, con el administrador de la base, después de dar de alta el
 * juego con alta-juego.js (JUEGO=demo):
 *   sqlcmd -S <servidor> -d <base> <autenticación> -b -I -i database/operaciones/igualar_clave_movil_demo.sql
 * y a continuación se repite alta-juego.js con IGUALAR_CLAVE=1, que apunta la clave en el fichero de credenciales y comprueba que cada cuenta
 * entra con ella. No imprime la clave.
 */

SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @Key NVARCHAR(64), @Now DATETIME2(3) = SYSUTCDATETIME();

SELECT @Key = credential.clave_autenticador
  FROM dbo.cuentas account
  JOIN dbo.credenciales credential ON credential.cuenta_id = account.id AND credential.segundo_factor_activo = 1
 WHERE account.sujeto_externo = 'demo-administracion'
   AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil scope JOIN dbo.centros center ON center.id = scope.centro_id
                WHERE scope.cuenta_id = account.id AND center.codigo = 'DEMOSTRACION');
IF @Key IS NULL
    THROW 50000, 'demo-administracion no existe en el centro DEMOSTRACION o aún no tiene el código del móvil activo.', 1;

UPDATE credential SET clave_autenticador = @Key, actualizada_en = @Now
  FROM dbo.credenciales credential
  JOIN dbo.cuentas account ON account.id = credential.cuenta_id
 WHERE account.sujeto_externo LIKE 'demo-%' AND account.sujeto_externo <> 'demo-administracion'
   AND credential.segundo_factor_activo = 1
   AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil scope JOIN dbo.centros center ON center.id = scope.centro_id
                WHERE scope.cuenta_id = account.id AND center.codigo = 'DEMOSTRACION');

PRINT CONCAT(N'Cuentas de la demostración con la clave del móvil de demo-administracion: ', @@ROWCOUNT, N'.');
