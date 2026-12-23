# ShiftManager

Sistema full-stack para la gestión de colaboradores y turnos laborales, desarrollado con **.NET 9**, **PostgreSQL**, **Angular 19** y **Docker Compose**.

## Stack Tecnológico

- **Backend:** ASP.NET Core Web API (.NET 9), Entity Framework Core 9, Npgsql, ClosedXML, Swashbuckle (Swagger/OpenAPI).
- **Base de Datos:** PostgreSQL 16 con índice compuesto `[EmployeeId, Date]` en la tabla `Shifts` y aplicación automática de migraciones al iniciar.
- **Integración Externa:** API pública [Nager.Date](https://date.nager.at/) para detección de feriados nacionales por código ISO de país y año.
- **Frontend:** Angular 19 (Standalone Components + Signals), servido mediante Nginx con proxy inverso hacia `/api`.
- **Testing:** xUnit (`ShiftManager.Tests`) con EF Core InMemory y stubs HTTP aislados (**34 pruebas automatizadas**).
- **Infraestructura:** Docker y Docker Compose (orquestación completa con `healthcheck`).

## Convención de Idioma

- **Código fuente e identificadores:** inglés (clases, métodos, propiedades, endpoints, migraciones y pruebas).
- **Interfaz, respuestas de error, Swagger y documentación:** español.

---

## Arquitectura y Reglas de Negocio

### 1. Detección de Solapes y Turnos Nocturnos
- Se soportan turnos nocturnos donde la hora de fin es menor que la hora de inicio (por ejemplo, `22:00` a `06:00` del día siguiente).
- `ShiftOverlapService` evalúa colisiones utilizando una **ventana de 3 días** (`Date - 1`, `Date`, `Date + 1`) para garantizar que un turno nocturno iniciado el día anterior no se solape con un turno del día actual, ni viceversa.
- Cualquier intento de crear o editar un turno solapado responde con **`409 Conflict`** y detalle claro en español.

### 2. Gestión de Errores y Validaciones
- `GlobalExceptionHandler` centraliza el manejo de excepciones no controladas.
- Validación estricta de DTOs (incluyendo fechas con `DateOnly?`, horarios válidos y unicidad de correo electrónico), devolviendo **`400 Bad Request`** o **`409 Conflict`** según corresponda.

### 3. Importación y Exportación de Excel (`.xlsx`)
- Implementado con **ClosedXML** en `ShiftExcelService`.
- **Importación parcial (`POST /api/Shifts/import`):** procesa cada fila de forma independiente, validando solapes tanto contra la base de datos como entre las filas de la misma planilla. Importa los registros válidos y devuelve un reporte detallado con el número de fila y motivo de cada rechazo.
- **Exportación (`GET /api/Shifts/export`):** genera un archivo `.xlsx` descargable con soporte para filtrado por rango de fechas (`from` y `to`).

### 4. Feriados Públicos y Resiliencia (`Nager.Date`)
- `HolidayService` consulta `Nager.Date` utilizando `IHttpClientFactory` con **caché en memoria de 24 horas** (`IMemoryCache`) por par `(countryCode, year)` y **timeout de 5 segundos**.
- **Degradación graciosa:** ante fallos de red, errores `5xx` o timeout, registra la incidencia en logs, **no envenena la caché** y devuelve `isAvailable: false` con lista vacía para que el sistema continúe operando sin interrupciones.
- Las consultas de turnos se enriquecen automáticamente con `isHoliday` y `holidayName`, y el frontend ofrece una alerta preventiva al seleccionar una fecha festiva.

---

## Ejecución Rápida con Docker Compose (Recomendado)

### Requisitos
- Docker Desktop / Docker Engine con Docker Compose v2.

### Levantar el entorno completo

```bash
git clone [https://github.com/fagnercanto/shift-manager.git](https://github.com/fagnercanto/shift-manager.git)
cd shift-manager
docker compose up --build -d
```

Al iniciar:
1. **PostgreSQL** arranca y valida su estado mediante `healthcheck`.
2. **ShiftManager.Api** espera a la base de datos, aplica automáticamente las migraciones de EF Core y expone la API.
3. **ShiftManager Web** compila el proyecto Angular en modo producción y lo sirve vía Nginx con proxy reverso a `/api`.

### Accesos

| Servicio | URL / Conexión |
| :--- | :--- |
| **Aplicación Web (Angular)** | `http://localhost:8080` |
| **API / Swagger UI** | `http://localhost:5007/swagger` |
| **PostgreSQL** | `localhost:5432` — DB: `shiftmanager` / User: `postgres` / Pass: `postgres` |

### Detener los contenedores

```bash
docker compose down
```

*(Para eliminar también el volumen de datos de PostgreSQL: `docker compose down -v`.)*

---

## Ejecución Local (Desarrollo)

### Backend (.NET 9)
```bash
cd ShiftManager.Api
dotnet run
```
Disponible en `http://localhost:5007`.

### Frontend (Angular 19)
```bash
cd shift-manager-web
npm install
npm start
```
Disponible en `http://localhost:4200` (CORS habilitado para desarrollo local).

---

## Pruebas Automatizadas

Ejecutar la suite completa desde la raíz del repositorio:

```bash
dotnet test
```

### Cobertura (34 pruebas en `ShiftManager.Tests`)
- **Solapes y turnos nocturnos (`19` pruebas):** turnos diurnos, nocturnos, cruces de medianoche, bordes exactos contiguos, edición excluyendo el propio turno y separación entre colaboradores.
- **Excel (`5` pruebas):** importación válida, importación parcial con reporte de errores por fila, detección de solapes internos en la planilla y contra base de datos, y exportación filtrada.
- **Feriados y resiliencia (`10` pruebas):** respuesta válida, hit de caché en memoria, `204`/`404`, recuperación tras error `500` sin cachear fallos, timeout, fallo de red y validación de entradas inválidas.

---

## Endpoints Principales

| Recurso | Método | Ruta | Descripción |
| :--- | :--- | :--- | :--- |
| **Colaboradores** | `GET` | `/api/Employees` | Lista todos los colaboradores |
| **Colaboradores** | `GET` | `/api/Employees/{id}` | Obtiene un colaborador por ID |
| **Colaboradores** | `POST` | `/api/Employees` | Crea un colaborador |
| **Colaboradores** | `PUT` | `/api/Employees/{id}` | Actualiza un colaborador |
| **Colaboradores** | `DELETE` | `/api/Employees/{id}` | Elimina un colaborador y sus turnos |
| **Turnos** | `GET` | `/api/Shifts` | Lista turnos (filtros: `employeeId`, `from`, `to`) con datos de feriado |
| **Turnos** | `POST` | `/api/Shifts` | Crea un turno validando solapes |
| **Turnos** | `PUT` | `/api/Shifts/{id}` | Actualiza un turno validando solapes |
| **Turnos** | `DELETE` | `/api/Shifts/{id}` | Elimina un turno |
| **Turnos (Excel)** | `POST` | `/api/Shifts/import` | Importación masiva desde `.xlsx` (`multipart/form-data`, campo `file`) |
| **Turnos (Excel)** | `GET` | `/api/Shifts/export` | Exportación a `.xlsx` (filtros opcionales: `from`, `to`) |
| **Feriados** | `GET` | `/api/Holidays` | Consulta feriados públicos (`countryCode`, `year`) |

---

## Estructura del Proyecto

```text
ShiftManager/
├── ShiftManager.Api/       # API REST .NET 9, EF Core, servicios de dominio, Excel y feriados
├── ShiftManager.Tests/     # Suite xUnit (34 pruebas unitarias y de integración en memoria)
├── shift-manager-web/      # SPA Angular 19 + configuración Nginx
├── docker-compose.yml      # Orquestación de PostgreSQL, API y Frontend
└── README.md               # Documentación técnica
```