-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.credenciales (
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    hash_contrasena NVARCHAR(512) NULL,
    sello_seguridad NVARCHAR(64) NULL,
    clave_autenticador NVARCHAR(64) NULL,
    segundo_factor_activo BIT NOT NULL CONSTRAINT DF_credenciales_2fa DEFAULT ((0)),
    intentos_fallidos INT NOT NULL CONSTRAINT DF_credenciales_intentos DEFAULT ((0)),
    bloqueada_hasta DATETIMEOFFSET(3) NULL,
    codigos_recuperacion NVARCHAR(MAX) NULL,
    actualizada_en DATETIME2(3) NOT NULL,
    codigo_correo_bloqueado_en DATETIME2(3) NULL,
    CONSTRAINT PK_credenciales PRIMARY KEY CLUSTERED (cuenta_id),
    CONSTRAINT FK_credenciales_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_credenciales_2fa CHECK ([segundo_factor_activo]=(0) OR [clave_autenticador] IS NOT NULL),
    CONSTRAINT CK_credenciales_intentos CHECK ([intentos_fallidos]>=(0))
);
GO
