# Especificación: Sensores Inerciales y Candidatos de Parada (EP-ML)

## Endpoints cubiertos
- `POST /api/v1/sensores/lotes`: Ingesta de lote de muestras del acelerómetro con verificación de consentimiento explícito del usuario y clasificación ML.
- `GET /api/v1/sensores/lotes`: Consulta de lotes procesados (filtrable por `rutaId`).
- `GET /api/v1/candidatos-parada`: Listado de paradas candidatas detectadas por telemetría (filtrable por `estado` y `rutaId`).
- `PATCH /api/v1/admin/candidatos-parada/{id}/validar`: Aprobación o rechazo administrativo (`AdminPolicy`) de un candidato de parada.

## Seguridad y validaciones
- `POST /api/v1/sensores/lotes` requiere usuario autenticado con consentimiento de sensores activo (`ConsentimientoSensores = true`).
- `PATCH /api/v1/admin/candidatos-parada/{id}/validar` requiere `AdminPolicy` y rate limiting `ConcurrentWrites`.

## Aprobación

- [x] Revisión de arquitectura y contrato completada — fecha: 2026-12-03
- [x] CHECKLIST_PR.md validado
- [x] Sin conflicto con constitution.md
