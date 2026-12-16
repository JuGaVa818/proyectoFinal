# Mi Pulperia de Barrio

Aplicacion ASP.NET Core MVC para inventarios, reservas y compras de una cadena de sucursales.

## Funcionalidad

- Mantenimientos de sucursales, clientes y productos con atributos JSON.
- Ingreso de inventario por sucursal.
- Reservas con limites de unidades y horas definidos por producto.
- Compra de reservas y cancelacion automatica de reservas vencidas.
- Consultas de clientes y productos por nombre.
- Circuit breaker por sucursal con periodo configurable.
- Políticas Polly que impiden ejecutar operaciones y consultas cuando el circuito está abierto.
- Expiración periódica mediante servicio hospedado.
- Bloqueo temporal de clientes con reservas vencidas reiteradas.

## Entregables

1. **Base de datos y mantenimientos:** [Database/README.md](Database/README.md)
   contiene el diagrama entidad-relación Mermaid, tablas y reglas; [Database/schema.sql](Database/schema.sql)
   define constraints, triggers, vistas y datos de demostración para todas las
   tablas operativas; las consultas SQL individuales están en la guía de base de
   datos. La aplicación incluye mantenimientos individuales de sucursales,
   clientes y productos.
2. **Procesos y consultas maestro-detalle:** búsquedas de clientes/productos,
   detalle de reservas, ingreso de inventario y reserva/compra/expiración.
   Polly administra el circuito por sucursal y SignalR refleja los cambios en
   las pantallas conectadas en tiempo real.

SignalR requiere conectividad al cliente JavaScript de Microsoft SignalR,
cargado desde cdnjs en el layout.

## Entregable 2: procesos y circuitos

- **Ingreso de inventario:** abra `Inventario`, elija sucursal, producto y
  cantidad. La aplicacion registra un ingreso por producto en una transaccion;
  PostgreSQL actualiza el saldo mediante el trigger existente.
- **Reserva:** abra `Reservas` > `Nueva reserva`, seleccione cliente, sucursal,
  producto y cantidad. La base valida existencias, minimo no reservable, limite
  por producto y vencimiento. Si la sucursal tiene su circuito abierto, la
  operacion responde como temporalmente no disponible sin consultar su
  inventario.
- **Compra:** en `Reservas`, use `Comprar` en una reserva vigente. El cambio a
  `COMPRADO` se aplica en PostgreSQL; el trigger libera la cantidad reservada.
- **Vencimiento:** `ReservationExpiryHostedService` revisa cada minuto las
  reservas vencidas de `user_03`; el trigger las cambia a `CANCELADO` y libera
  las unidades reservadas.
- **Circuitos Polly:** en `Estado de sucursales`, abra o cierre el circuito de
  cada sucursal para simular una agencia fuera de linea. Tambien se abre tras
  alcanzar el umbral de fallos y vuelve a cerrarse al terminar el periodo
  configurado en `CircuitBreaker:OpenSeconds`.
- **SignalR:** los cambios se publican por `/hubs/circuits` como
  `CircuitStatusChanged`. Las paginas `Estado de sucursales` y
  `Existencias por sucursal` atenuan la fila de la agencia abierta y muestran
  el aviso de indisponibilidad en tiempo real.

## Inicio

1. Para la base alojada del curso, use el esquema existente `user_03`; ya tiene
   sucursales, clientes, productos, inventario, ingresos, reservas, triggers,
   vistas y datos de demostracion. No ejecute `Database/schema.sql` en esa base:
   corresponde al esquema normalizado `pulperia` para una base vacia.
2. Configure la cadena de conexion en `connection-string.txt` (archivo ignorado
   por Git) o en User Secrets:

```powershell
dotnet user-secrets set "ConnectionStrings:Pulperia" "Host=<servidor>;Port=5432;Database=advanced_programming;Username=user_03;Password=<clave>;SSL Mode=Require;Trust Server Certificate=true;Search Path=user_03"
```

3. Inicie:

```powershell
dotnet run
```

## Adaptacion al esquema existente `user_03`

La aplicacion mapea sus entidades al esquema `user_03` mediante EF Core. Ese
esquema guarda un producto por ingreso y por reserva; por eso se genera un
registro por cada producto. Los triggers de PostgreSQL aplican los movimientos
de inventario y validan las transiciones de reservas. La existencia disponible
ya excluye las unidades reservadas, y el vencimiento se calcula en horas por
producto. Las compras se reflejan como reservas en estado `COMPRADO` y en la
vista `v_reservas_detalle`; este esquema no tiene tablas separadas de detalles
ni de compras.

## Pruebas

Ejecute las pruebas unitarias de C#:

```powershell
dotnet test .\MiPulperiaDeBarrio.Tests\MiPulperiaDeBarrio.Tests.csproj
```

Las reglas de integridad, triggers, movimientos de inventario y materialización
de compras se verifican adicionalmente con las suites PostgreSQL
`Database\tests.sql` y `Database\tests_app_permissions.sql`, contra una base
inicializada con `Database\schema.sql`.
Esas suites corresponden al esquema normalizado `pulperia`; no se ejecutan
contra el esquema preexistente `user_03`.

Aplicacion web desarrollada con ASP.NET Core MVC 10.

## Requisitos

- .NET SDK 10
- PostgreSQL

## Ejecucion

```powershell
dotnet run --project .\MiPulperiaDeBarrio\MiPulperiaDeBarrio.csproj
```
