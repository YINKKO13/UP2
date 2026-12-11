-- Укажите номер рабочего места и доступную службе SQL Server папку; создайте папку заранее.
USE master;
GO
DECLARE @file nvarchar(260)=N'C:\Backup\Materials\user НомерРабочегоМеста.bak';
BACKUP DATABASE [PracticeMaterials] TO DISK=@file WITH COPY_ONLY, INIT, CHECKSUM, STATS=10;
RESTORE VERIFYONLY FROM DISK=@file WITH CHECKSUM;
-- Для полного пробного восстановления используйте SSMS Restore Database в отдельную БД; задайте новые пути MDF/LDF.
