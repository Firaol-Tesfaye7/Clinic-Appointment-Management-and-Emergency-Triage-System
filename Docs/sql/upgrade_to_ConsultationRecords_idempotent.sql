BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE TABLE [Consultations] (
        [Id] int NOT NULL IDENTITY,
        [AppointmentId] int NOT NULL,
        [PatientProfileId] int NOT NULL,
        [DoctorProfileId] int NOT NULL,
        [ClinicalNotes] nvarchar(4000) NULL,
        [Diagnosis] nvarchar(1000) NULL,
        [TreatmentPlan] nvarchar(2000) NULL,
        [Prescriptions] nvarchar(2000) NULL,
        [FollowUpInstructions] nvarchar(1000) NULL,
        [FollowUpDate] date NULL,
        [IsFinalized] bit NOT NULL,
        [FinalizedAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NULL,
        [RowVersion] rowversion NULL,
        CONSTRAINT [PK_Consultations] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Consultations_Appointments_AppointmentId] FOREIGN KEY ([AppointmentId]) REFERENCES [Appointments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Consultations_DoctorProfiles_DoctorProfileId] FOREIGN KEY ([DoctorProfileId]) REFERENCES [DoctorProfiles] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Consultations_PatientProfiles_PatientProfileId] FOREIGN KEY ([PatientProfileId]) REFERENCES [PatientProfiles] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE TABLE [ConsultationAddenda] (
        [Id] int NOT NULL IDENTITY,
        [ConsultationId] int NOT NULL,
        [Text] nvarchar(2000) NOT NULL,
        [AuthorUserId] nvarchar(450) NOT NULL,
        [AuthorName] nvarchar(200) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_ConsultationAddenda] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ConsultationAddenda_Consultations_ConsultationId] FOREIGN KEY ([ConsultationId]) REFERENCES [Consultations] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_ConsultationAddenda_ConsultationId_CreatedAt] ON [ConsultationAddenda] ([ConsultationId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Consultations_AppointmentId] ON [Consultations] ([AppointmentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_Consultations_DoctorProfileId_PatientProfileId] ON [Consultations] ([DoctorProfileId], [PatientProfileId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    CREATE INDEX [IX_Consultations_PatientProfileId_CreatedAt] ON [Consultations] ([PatientProfileId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207223554_ConsultationRecords'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207223554_ConsultationRecords', N'10.0.0');
END;

COMMIT;
GO


