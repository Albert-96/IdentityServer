# U5 Functional Design questions

## Q1. Backup responsibility before a schema upgrade

C12 requires the migration executable to validate an approved backup before changing a database. Should an operator create the backup and supply its reference for validation, or should the migration workflow create the backup itself and record the result before applying changes?

[Answer]: The operator creates the backup and then starts migration under the SOP. The migration job does not validate the backup.
