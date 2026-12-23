# ShiftManager

Aplicación full-stack para la gestión de colaboradores y turnos de trabajo de equipos internacionales, desarrollada con **.NET 9**, **PostgreSQL**, **Angular 19** y **Docker Compose**.

---

## Stack Tecnológico

- **Backend:** ASP.NET Core Web API (.NET 9), Entity Framework Core 9, Npgsql, ClosedXML, Swashbuckle (OpenAPI / Swagger).
- **Base de Datos:** PostgreSQL 16 con índice compuesto `[EmployeeId, Date]` en `Shifts` y ejecución automática de migraciones al iniciar.
- **API Externa:** [Nager.Date](https://date.nager.at/) para la consulta de días festivos por código ISO de país y año.
- **Frontend:** Angular 19 (Standalone Components + Signals), servido mediante Nginx con proxy inverso hacia `/api`.
- **Pruebas Automatizadas:** xUnit (`ShiftManager.Tests`) con EF Core InMemory y stubs HTTP aislados (**34 pruebas**).
- **Contenedores:** Docker y Docker Compose (orquestación completa con `healthcheck`).

---

## Ejecución Rápida con Docker (Un Único Comando)

### Requisitos
- Docker Desktop / Docker Engine con Docker Compose.

### Levantar el entorno completo

```bash
git clone [https://github.com/fagnercanto/shift-manager.git](https://github.com/fagnercanto/shift-manager.git)
cd shift-manager
docker compose up --build
```

*(También es compatible con `docker-compose up --build` o en segundo plano agregando `-d`.)*

Al arrancar:
1. **PostgreSQL** inicia y valida su disponibilidad mediante `healthcheck`.
2. **ShiftManager.Api** espera a que la base de datos esté lista, aplica automáticamente las migraciones de EF Core y expone la API.
3. **ShiftManager Web** compila el frontend en modo producción y lo sirve vía Nginx reenviando `/api` al contenedor de la API.

### Accesos

| Servicio | URL / Datos de conexión |
| :--- | :--- |
| **Aplicación Web (Angular)** | `http://localhost:8080` |
| **API / Swagger UI** | `http://localhost:5007/swagger` |
| **PostgreSQL** | `localhost:5432` — DB: `shiftmanager` / User: `postgres` / Pass: `postgres` |

### Detener el entorno

```bash
docker compose down
```

*(Para limpiar también el volumen de datos: `docker compose down -v`.)*

---

## Ejecución Local (Desarrollo)

### Backend (.NET 9)
```bash
cd ShiftManager.Api
dotnet run
```
Disponible en `http://localhost:5007` (Swagger en `http://localhost:5007/swagger`).

### Frontend (Angular 19)
```bash
cd shift-manager-web
npm install
npm start
```
Disponible en `http://localhost:4200` (CORS habilitado en la API para desarrollo local).

---

## Pruebas Automatizadas

Desde la raíz del repositorio:

```bash
dotnet test
```

### Enfoque y cobertura (34 pruebas en `ShiftManager.Tests`)
Se priorizó cubrir la lógica crítica de negocio, los casos límite y los puntos de fallo externos en lugar de pruebas triviales:

- **Solapes y turnos nocturnos (`19` pruebas):** turnos diurnos, turnos nocturnos con cruce de medianoche, colisión con el día anterior/siguiente, turnos contiguos exactos sin solape, edición excluyendo el propio turno y aislamiento entre colaboradores.
- **Importación y exportación de Excel (`5` pruebas):** carga válida, importación parcial con reporte por fila, detección de solapes tanto contra la base de datos como entre filas del mismo archivo, y exportación filtrada por rango de fechas.
- **Integración con Nager.Date y resiliencia (`10` pruebas):** respuesta válida, hit de caché en memoria, manejo de `204`/`404`, recuperación tras error `500` sin cachear fallos, timeout, error de red y validación de parámetros inválidos.

---

## Decisiones de Diseño y Resolución de Ambigüedades

1. **Turnos nocturnos y ventana de 3 días (`ShiftOverlapService`):**
   - El enunciado no especifica el comportamiento cuando `HoraFin < HoraInicio`. Se asumió que representa un **turno nocturno** que finaliza al día siguiente (ej.: `22:00` a `06:00`).
   - La validación proyecta los turnos en una ventana de **3 días** (`Date - 1`, `Date`, `Date + 1`) para evitar colisiones invisibles al cruzar la medianoche.
2. **Turnos contiguos:**
   - Un turno que termina exactamente cuando comienza otro (ej.: `08:00–16:00` y `16:00–00:00`) se considera **válido y no solapado** (comparación estricta en extremos).
3. **Importación de Excel con éxito parcial (`ShiftExcelService`):**
   - En lugar de abortar todo el archivo ante una fila inválida, cada fila se valida de forma independiente (formato, colaborador existente, solape contra base de datos y solape con filas previas de la misma planilla). Se persisten las filas válidas y se devuelve un informe detallado con número de fila y motivo de cada rechazo.
   - **Formato esperado del `.xlsx`:** columnas `Email`, `Fecha`, `HoraInicio`, `HoraFin`.
4. **Resiliencia ante fallos de la API externa (`HolidayService`):**
   - Consumo de `Nager.Date` mediante `IHttpClientFactory` con **caché en memoria de 24 horas** (`IMemoryCache`) por clave `(countryCode, year)` y **timeout de 5 segundos**.
   - Si la API externa falla, devuelve `5xx` o excede el timeout, se registra el log, **no se cachea el error** y el sistema degrada con gracia (`isAvailable: false`, lista vacía) sin bloquear las operaciones de turnos.
   - Cuando `Nager.Date` devuelve múltiples festivos regionales en la misma fecha, los nombres locales se agrupan para evitar colisiones de clave.
5. **Modelo de fechas y horas (`DateOnly` y `TimeOnly`):**
   - Se utilizaron `DateOnly` y `TimeOnly` para representar horarios locales de turno sin introducir complejidad innecesaria de zonas horarias en el alcance actual.
6. **Manejo centralizado de errores y códigos HTTP:**
   - `GlobalExceptionHandler` captura excepciones no controladas. Las reglas de dominio devuelven códigos semánticos claros (`400 Bad Request`, `404 Not Found`, `409 Conflict` para solapes y correos duplicados) con mensajes en español.
7. **Convención de idioma:**
   - Código fuente, identificadores, migraciones y pruebas en **inglés**; interfaz de usuario, mensajes de error, Swagger y documentación en **español**.
8. **Arquitectura pragmática:**
   - Se optó por una estructura limpia por capas dentro de `ShiftManager.Api` (Controllers, Services, Data, Models, DTOs) en lugar de dividir en múltiples proyectos de Clean Architecture, manteniendo baja fricción y alta legibilidad para el tamaño de la solución.

---

## Qué Se Dejó Fuera (y Por Qué)

Para mantener un alcance bien acotado, funcional y fácil de revisar dentro del esfuerzo esperado:

- **Autenticación y autorización (JWT / Roles):** no forma parte de los requisitos y añadiría gestión de usuarios/permisos que desvía el foco del dominio de turnos.
- **Conversión de zonas horarias (UTC / IANA por colaborador):** se trabajó con fecha y hora local del colaborador mediante `DateOnly`/`TimeOnly`; el soporte multi-timezone para turnos que cruzan cambios de horario (DST) sería una evolución posterior.
- **Paginación, ordenamiento avanzado y filtros combinados complejos en servidor:** prescindibles para el volumen esperado en esta prueba; los listados ya cuentan con índice compuesto `[EmployeeId, Date]` en PostgreSQL listo para escalar.
- **Procesamiento asíncrono en segundo plano para archivos Excel masivos:** la importación síncrona con ClosedXML resuelve archivos operativos habituales de forma directa y entrega feedback inmediato al usuario.
- **Pruebas E2E y tests unitarios de frontend (Karma/Playwright):** se concentró el esfuerzo de testing en el backend, donde residen las reglas de negocio críticas (solapes, Excel y fallos de red en `Nager.Date`).
- **Librerías pesadas de UI (Angular Material / PrimeNG):** siguiendo la indicación de no invertir tiempo en diseño visual, se utilizó CSS nativo limpio y responsivo.

---

## Uso de Herramientas de IA

Durante el desarrollo se utilizó **Google Gemini** como asistente técnico de apoyo (pair programming) para:

- Acelerar la escritura de código repetitivo (boilerplate de componentes Angular, configuración de `Dockerfile`, `nginx.conf` y `docker-compose.yml`).
- Contrastar y enumerar casos límite en la lógica de solapes de turnos nocturnos y escenarios de resiliencia HTTP.
- Revisar la estructura y redacción en español del `README.md` y de los mensajes de error de la API.

Todas las decisiones de arquitectura, diseño de base de datos, validación de reglas de negocio, revisión del código generado, ejecución de pruebas (`34/34`) y verificación punta a punta en Docker fueron realizadas y controladas directamente por el autor.

---

## Endpoints Principales

| Recurso | Método | Ruta | Descripción |
| :--- | :--- | :--- | :--- |
| **Colaboradores** | `GET` | `/api/Employees` | Lista todos los colaboradores |
| **Colaboradores** | `GET` | `/api/Employees/{id}` | Obtiene un colaborador por ID |
| **Colaboradores** | `POST` | `/api/Employees` | Crea un colaborador |
| **Colaboradores** | `PUT` | `/api/Employees/{id}` | Actualiza un colaborador |
| **Colaboradores** | `DELETE` | `/api/Employees/{id}` | Elimina un colaborador y sus turnos |
| **Turnos** | `GET` | `/api/Shifts` | Lista turnos (`employeeId`, `from`, `to`) con indicador de festivo |
| **Turnos** | `POST` | `/api/Shifts` | Crea un turno validando solapes |
| **Turnos** | `PUT` | `/api/Shifts/{id}` | Actualiza un turno validando solapes |
| **Turnos** | `DELETE` | `/api/Shifts/{id}` | Elimina un turno |
| **Turnos (Excel)** | `POST` | `/api/Shifts/import` | Importa turnos desde `.xlsx` (`multipart/form-data`, campo `file`) |
| **Turnos (Excel)** | `GET` | `/api/Shifts/export` | Exporta turnos a `.xlsx` (filtros opcionales `from`, `to`) |
| **Festivos** | `GET` | `/api/Holidays` | Consulta festivos públicos (`countryCode`, `year`) |

---

## Estructura del Repositorio

```text
ShiftManager/
├── ShiftManager.Api/       # API REST .NET 9, EF Core, servicios de dominio, Excel y festivos
├── ShiftManager.Tests/     # Suite xUnit (34 pruebas)
├── shift-manager-web/      # Frontend SPA Angular 19 + Nginx
├── docker-compose.yml      # Orquestación de PostgreSQL, API y Web
└── README.md               # Documentación técnica y decisiones de diseño
```