# Diagrama 59: Sensores y Candidatos de Parada

```mermaid
flowchart LR
  App[App Móvil] -->|POST /api/v1/sensores/lotes| API[BusTrack API]
  API -->|Inferencia| ML[BusTrack ML]
  Admin[Panel Admin] -->|PATCH validar| API
```
