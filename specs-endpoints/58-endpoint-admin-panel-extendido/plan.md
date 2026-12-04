# Plan 58: Panel Administrativo Extendido

- Implementar gestión administrativa de cuentas (`PATCH /api/v1/usuarios/{id}/estado`, `DELETE /api/v1/usuarios/{id}`).
- Implementar auditoría (`GET /api/v1/admin/auditoria`), sonda consolidada (`GET /api/v1/admin/salud-servicios`) y configuración (`GET/PUT /api/v1/admin/configuracion`).
- Validar con pruebas unitarias e integración.
