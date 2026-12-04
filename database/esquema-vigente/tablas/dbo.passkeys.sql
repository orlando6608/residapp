-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.passkeys (
    credencial_id VARBINARY(900) NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    clave_publica VARBINARY(1024) NOT NULL,
    nombre NVARCHAR(100) NULL,
    creada_en DATETIME2(3) NOT NULL,
    contador_firmas BIGINT NOT NULL CONSTRAINT DF_passkeys_contador DEFAULT ((0)),
    transportes NVARCHAR(200) NULL,
    verificada BIT NOT NULL,
    copia_posible BIT NOT NULL,
    copiada BIT NOT NULL,
    CONSTRAINT PK_passkeys PRIMARY KEY CLUSTERED (credencial_id),
    CONSTRAINT FK_passkeys_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_passkeys_contador CHECK ([contador_firmas]>=(0) AND [contador_firmas]<=(4294967295.))
);
GO
CREATE NONCLUSTERED INDEX IX_passkeys_cuenta ON dbo.passkeys (cuenta_id);
GO
