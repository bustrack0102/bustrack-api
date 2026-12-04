# Especificación: Endpoints Extendidos del Panel Administrativo

## Endpoints cubiertos
- `PATCH /api/v1/usuarios/{id}/estado`: Habilita o inhabilita una cuenta de usuario (revoca `refresh_tokens` activos al inhabilitar; bloquea auto-inhabilitación).
- `DELETE /api/v1/usuarios/{id}`: Elimina una cuenta de usuario desde el panel administrativo (bloquea auto-eliminación).
- `GET /api/v1/admin/auditoria`: Retorna sesiones activas vigentes e histórico reciente de actividad de usuarios, GenAI, ML e importaciones.
- `GET /api/v1/admin/salud-servicios`: Sonda consolidada con caché de 15 s (API Core, MongoDB, BusTrack GenAI, BusTrack ML).
- `GET /api/v1/admin/configuracion` y `PUT /api/v1/admin/configuracion`: Lectura y actualización persistida de la configuración del panel administrativo.

## Seguridad
- Todos los endpoints requieren `Authorization: Bearer <JWT>` con política `AdminPolicy` (`rol = Admin`).
- Rate limiting aplicado (`Admin` para lectura, `ConcurrentWrites` para escritura).

## Aprobación

- [x] Revisión de arquitectura y contrato completada — fecha: 2026-12-03
- [x] CHECKLIST_PR.md validado
- [x] Sin conflicto con constitution.md
