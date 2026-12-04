# Diagrama 58: Panel Administrativo Extendido

```mermaid
flowchart LR
  Admin[Panel Admin] -->|Bearer JWT| API[AdminController / UsuariosController]
  API --> Mongo[(MongoDB Atlas)]
  API --> GenAI[BusTrack GenAI]
  API --> ML[BusTrack ML]
```
