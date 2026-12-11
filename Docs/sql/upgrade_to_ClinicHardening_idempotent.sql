BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE SEQUENCE [PatientNumberSeq] START WITH 1 INCREMENT BY 1 NO CYCLE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [PatientProfiles] ADD [PatientNumber] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [NurseProfiles] ADD [RowVersion] rowversion NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[AspNetUsers]') AND [c].[name] = N'PhoneNumber');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [AspNetUsers] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [AspNetUsers] ALTER COLUMN [PhoneNumber] nvarchar(450) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [AspNetUsers] ADD [MustChangePassword] bit NOT NULL DEFAULT CAST(0 AS bit);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    ALTER TABLE [AppointmentPayments] ADD [RowVersion] rowversion NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE TABLE [PendingRegistrations] (
        [Id] int NOT NULL IDENTITY,
        [NormalizedEmail] nvarchar(256) NOT NULL,
        [Email] nvarchar(256) NOT NULL,
        [FirstName] nvarchar(100) NOT NULL,
        [MiddleName] nvarchar(100) NOT NULL,
        [LastName] nvarchar(100) NOT NULL,
        [DateOfBirth] date NOT NULL,
        [Gender] nvarchar(20) NULL,
        [PhoneNumber] nvarchar(30) NOT NULL,
        [Address] nvarchar(300) NULL,
        [EmergencyContactName] nvarchar(100) NULL,
        [EmergencyContactRelationship] nvarchar(50) NULL,
        [EmergencyContactPhone] nvarchar(30) NULL,
        [BloodType] nvarchar(10) NULL,
        [Allergies] nvarchar(1000) NULL,
        [ChronicConditions] nvarchar(1000) NULL,
        [CurrentMedications] nvarchar(1000) NULL,
        [PasswordHash] nvarchar(max) NOT NULL,
        [CodeHash] nvarchar(128) NOT NULL,
        [CodeExpiresAt] datetime2 NOT NULL,
        [FailedAttempts] int NOT NULL,
        [SendCount] int NOT NULL,
        [LastSentAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PendingRegistrations] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'IF EXISTS (SELECT 1 FROM AspNetUsers WHERE PhoneNumber IS NOT NULL GROUP BY PhoneNumber HAVING COUNT(*) > 1)
        THROW 50001, ''Migration blocked: duplicate phone numbers exist in AspNetUsers. Resolve them (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'UPDATE AppointmentPayments SET TransactionReference = UPPER(LTRIM(RTRIM(TransactionReference))) WHERE TransactionReference IS NOT NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'IF EXISTS (SELECT 1 FROM AppointmentPayments WHERE TransactionReference IS NOT NULL GROUP BY TransactionReference HAVING COUNT(*) > 1)
        THROW 50002, ''Migration blocked: the same TransactionReference is used by more than one payment. Review these payments (see Docs/DEPLOYMENT_GUIDE.md section 6) and re-run.'', 1;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'DECLARE @id int, @n bigint;
    DECLARE c CURSOR LOCAL FAST_FORWARD FOR SELECT Id FROM PatientProfiles WHERE PatientNumber IS NULL ORDER BY Id;
    OPEN c; FETCH NEXT FROM c INTO @id;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        SET @n = NEXT VALUE FOR PatientNumberSeq;
        UPDATE PatientProfiles SET PatientNumber = CONCAT(''PT-'', YEAR(CreatedAt), ''-'', RIGHT(CONCAT(''000000'', CAST(@n AS varchar(20))), 6)) WHERE Id = @id;
        FETCH NEXT FROM c INTO @id;
    END
    CLOSE c; DEALLOCATE c;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'UPDATE TriageCases SET Status = 10 WHERE Status = 0 AND AssignedNurseProfileId IS NULL AND AssignedDoctorProfileId IS NULL;');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_PatientProfiles_PatientNumber] ON [PatientProfiles] ([PatientNumber]) WHERE [PatientNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_AspNetUsers_PhoneNumber] ON [AspNetUsers] ([PhoneNumber]) WHERE [PhoneNumber] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_AppointmentPayments_TransactionReference] ON [AppointmentPayments] ([TransactionReference]) WHERE [TransactionReference] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PendingRegistrations_NormalizedEmail] ON [PendingRegistrations] ([NormalizedEmail]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261112094227_ClinicHardening'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261112094227_ClinicHardening', N'10.0.0');
END;

COMMIT;
GO

