# Base de datos: Mi Pulperia de Barrio

El esquema y los datos de demostracion estan en [`schema.sql`](./schema.sql).
La suite de comprobaciones esta en [`tests.sql`](./tests.sql).
La prueba que se conecta con el rol de aplicacion esta en
[`tests_app_permissions.sql`](./tests_app_permissions.sql).
El script se ejecuta una vez sobre una base de datos PostgreSQL vacia:

```powershell
psql "Host=<servidor>;Port=5432;Database=<base>;Username=<usuario>;Password=<contraseña>;SSL Mode=Require" -f MiPulperiaDeBarrio\Database\schema.sql
```

No es un script de migracion ni de reinstalacion: no elimina ni reemplaza
objetos existentes. Requiere PostgreSQL con soporte para `jsonb`, identity
columns, triggers de restriccion diferibles y `SKIP LOCKED`.

La aplicacion se adapto a la base alojada existente, cuyo esquema es `user_03`
y tiene un modelo anterior con reservas e ingresos de un producto por fila.
Este `schema.sql` crea el modelo normalizado `pulperia` para una base vacia; no
lo ejecute en la base del curso ni sobre `user_03`.

## Modelo entidad-relacion

```mermaid
erDiagram
    SUCURSALES ||--o{ INVENTARIO_SUCURSAL : tiene
    PRODUCTOS ||--o{ INVENTARIO_SUCURSAL : existe_en
    SUCURSALES ||--o{ INGRESOS_INVENTARIO : recibe
    INGRESOS_INVENTARIO ||--|{ DETALLES_INGRESO : contiene
    INGRESOS_INVENTARIO ||--|| INGRESOS_CONFIRMACIONES : confirma
    PRODUCTOS ||--o{ DETALLES_INGRESO : ingresa
    CLIENTES ||--o{ RESERVAS : realiza
    SUCURSALES ||--o{ RESERVAS : atiende
    RESERVAS ||--|{ DETALLES_RESERVA : contiene
    RESERVAS ||--|| RESERVAS_CONFIRMACIONES : confirma
    PRODUCTOS ||--o{ DETALLES_RESERVA : reservado
    RESERVAS ||--o| COMPRAS : materializa
    COMPRAS ||--|{ DETALLES_COMPRA : contiene
    DETALLES_RESERVA ||--o| DETALLES_COMPRA : materializa
```

## Tablas y relaciones

| Tabla | Responsabilidad y campos relevantes |
|---|---|
| `sucursales` | Catálogo de sucursales, ubicación, contacto y estado activo. |
| `clientes` | Identificación, nombre, correo único sin distinguir mayúsculas y estado activo. |
| `productos` | SKU, precio vigente, atributos `jsonb`, máximo por producto en una reserva, tiempo máximo en minutos y existencia mínima. |
| `inventario_sucursal` | Saldo compuesto por sucursal/producto: `on_hand` es el físico y `reserved_qty` el apartado. |
| `ingresos_inventario` | Cabecera inmutable de una recepción. Folio y clave de idempotencia únicos. |
| `detalles_ingreso` | Líneas inmutables de productos/cantidades recibidas. Una línea única por producto e ingreso. |
| `ingresos_confirmaciones` | Sello inmutable que se crea al confirmar la transacción que contiene la cabecera y todas sus líneas. |
| `reservas` | Cabecera con cliente, sucursal, código, estado y fechas. |
| `detalles_reserva` | Una línea por producto y reserva; persiste cantidad, precio y vencimiento propios. |
| `reservas_confirmaciones` | Sello inmutable que cierra los detalles al confirmar la transacción de creación de la reserva. |
| `compras` | Materialización única de una reserva comprada; conserva cliente, sucursal, fecha y total. |
| `detalles_compra` | Copia inmutable de las líneas compradas, relacionada tanto con la compra como con el detalle reservado. |

Una clave foránea compuesta obliga a que cliente y sucursal de una compra sean
los mismos de su reserva. Otra clave foránea compuesta obliga a que cada línea
de compra replique producto, cantidad y precio de una línea de esa reserva.
`compras.reserva_id` es único, por lo que una reserva no se materializa dos
veces.

## Reglas de inventario y concurrencia

- Disponible para consulta: `on_hand - reserved_qty`.
- Reservable: `on_hand - reserved_qty - existencia_minima`.
- Una reserva bloquea su fila de inventario (`FOR UPDATE`), verifica sucursal,
  cliente y producto activos, máximo por producto en **esa reserva**, y la
  existencia mínima antes de sumar a `reserved_qty`.
- Cambiar la existencia mínima también bloquea el inventario del producto y
  rechaza un valor que dejaría alguna sucursal por debajo del nuevo mínimo.
- No se descuenta `on_hand` al reservar. Al comprar se descuentan `on_hand` y
  `reserved_qty`; al cancelar solo se descuenta `reserved_qty`. Las operaciones
  se ejecutan en la misma transacción del cambio de estado.
- El bloqueo de las filas de reserva e inventario serializa las operaciones
  concurrentes. Si una transacción no puede completar todas sus líneas, se
  revierte junto con sus cambios de saldo. Como siempre con PostgreSQL, un
  deadlock puede abortar una transacción; la aplicación puede reintentar la
  transacción completa, nunca solo una parte.

`existencia_minima` pertenece al producto y aplica por igual a cada sucursal.
`max_reserva_unidades` limita la cantidad de ese producto en cada reserva
individual; no se suman otras reservas activas del mismo cliente.

## Ingresos inmutables y transaccionales

Se elimina el ciclo `DRAFT`/`POSTED`. Cada recepción se escribe con una cabecera
y una o más líneas dentro de la misma transacción:

```sql
BEGIN;

WITH nuevo_ingreso AS (
    INSERT INTO pulperia.ingresos_inventario
        (clave_idempotencia, folio, sucursal_id, referencia)
    VALUES
        ('aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa',
         'ING-EJEMPLO-001', 1, 'Recepcion de proveedor')
    RETURNING ingreso_id, sucursal_id
)
INSERT INTO pulperia.detalles_ingreso
    (ingreso_id, sucursal_id, producto_id, cantidad, costo_unitario)
SELECT ingreso_id, sucursal_id, 1, 4, 12000.00 FROM nuevo_ingreso
UNION ALL
SELECT ingreso_id, sucursal_id, 3, 10, 2500.00 FROM nuevo_ingreso;

COMMIT;
```

Cada `INSERT` de detalle suma su cantidad a `on_hand` mediante un trigger, en
la misma transacción. Al confirmar, un trigger diferido comprueba que exista
al menos una línea y crea `ingresos_confirmaciones`. Desde ese momento no se
pueden agregar más líneas, ni siquiera mediante una sentencia SQL directa.
Una cabecera sin líneas no puede confirmarse. Si falla una línea o el
`COMMIT`, se revierten las líneas, la confirmación y los saldos. No se puede
editar, borrar ni truncar una cabecera, línea o confirmación. La clave de
idempotencia única rechaza un reintento de la misma recepción, evitando aplicar
el ingreso dos veces.

La aplicación debe generar una `clave_idempotencia` UUID una sola vez por
solicitud de ingreso y reutilizarla en todos sus reintentos. Si el primer
`COMMIT` tuvo éxito pero se perdió la respuesta, el nuevo `INSERT` de cabecera
fallará por la restricción `UNIQUE` (`SQLSTATE 23505`) antes de insertar líneas.
La aplicación debe revertir la transacción fallida y consultar
`ingresos_inventario` por esa clave; si existe, debe devolver el ingreso ya
registrado y no volver a insertar sus detalles. Si no existe, puede repetir la
operación con la misma clave. No debe generar una clave nueva al reintentar ni
tratar cualquier conflicto de folio como un reintento idempotente. La misma
clave tampoco debe reutilizarse para una solicitud con contenido distinto; al
resolver un conflicto, la aplicación debe verificar que el ingreso existente
corresponda a la solicitud original.

Las líneas tienen una fila por producto e ingreso. Si un proveedor entrega el
mismo producto en varios lotes, se agregan en una línea o se registran como
ingresos distintos con folios/identificadores de idempotencia diferentes.

## Reservas, compras y vencimientos

Cabecera y detalles se insertan en una sola transacción. El trigger de detalle
captura el precio vigente y calcula `vence_en` como su instante de creación más
`max_reserva_minutos`. Al `COMMIT`, un trigger diferido verifica que exista al
menos un detalle y escribe `reservas_confirmaciones`. Una vez confirmado el
registro, no se pueden añadir más detalles; el trigger comprueba el sello
incluso si alguien intenta insertar directamente mediante SQL. Una cabecera
vacía no puede confirmarse ni pasar a un estado final.

La reserva completa vence en el **vencimiento más próximo** de sus detalles:
cuando `min(detalles_reserva.vence_en) <= ahora`, se cancela la cabecera y se
libera el inventario de todas sus líneas. `expire_reservations(limite)` procesa
vencidas en lotes, usa `FOR UPDATE SKIP LOCKED` para permitir varios workers y
solamente cambia reservas `RESERVADO`. El cambio y la liberación ocurren una
sola vez, porque solo se permiten transiciones `RESERVADO` a `COMPRADO` o
`CANCELADO`; los estados finales no se pueden revertir.

No se puede comprar si venció cualquiera de los detalles. Al comprar, un
trigger descuenta el inventario físico y reservado, y crea compra y líneas en
la misma transacción. Triggers diferidos rechazan confirmar una compra sin
líneas, con un número de líneas distinto al de la reserva o con un total
diferente. También rechazan confirmar una reserva como `COMPRADO` si no existe
su compra completa. Cualquier error revierte el cambio completo. Los registros
de compra y sus líneas no admiten actualizaciones, borrado ni truncamiento.

La base conserva la transición a `CANCELADO` requerida por el vencimiento, pero
no se debe exponer una acción o endpoint para que un cliente cancele su reserva
manualmente. La cancelación automática se invocará desde un `BackgroundService`
de ASP.NET Core MVC: el worker ejecutará periódicamente la función en una
transacción breve, por ejemplo cada minuto, con un lote acotado. Varios workers
pueden coexistir; `SKIP LOCKED` evita que procesen simultáneamente la misma fila.
El worker debe pasar su `CancellationToken`, registrar errores y continuar en
el siguiente intervalo sin ocultar fallos.

La operación SQL que ejecutará ese servicio es:

```sql
SELECT pulperia.expire_reservations(500) AS reservas_canceladas;
```

El rol de aplicación tiene `EXECUTE` sobre esta función. El resultado es la
cantidad de reservas vencidas procesadas en esa llamada; `0` significa que no
había filas disponibles para vencer en ese lote.

El estado de Polly **Circuit Breaker no se persiste en PostgreSQL**. La
aplicación administra un circuito independiente por sucursal y publica sus
transiciones por SignalR en `/hubs/circuits`. Las búsquedas de productos
omiten la consulta de existencias de sucursales con el circuito abierto. El
front-end atenúa sus filas y actualiza el estado sin recargar la página.

## Vistas

- `v_products_by_branch`: catálogo completo por sucursal, estado de actividad,
  saldo físico, reservado, disponible y reservable. Incluye combinaciones sin
  fila de inventario, con cantidades en cero.
- `v_inventory`: resumen de saldos para filas de inventario existentes.
- `v_reservations`: consulta maestro con cliente e identificación, sucursal,
  fecha, estado, total valorizado y vencimiento más próximo.
- `v_reservation_details`: consulta detalle con cliente, identificación,
  sucursal, producto, cantidad, precio, subtotal, vencimiento individual y
  resultado/estado de la reserva.

Consultas SQL individuales para ejecutar desde `psql`:

```sql
-- Inventario por sucursal y producto, incluido disponible/reservado.
SELECT * FROM pulperia.v_products_by_branch
ORDER BY producto, sucursal;

-- Vista maestra y detalle de reservas; ordenar por fecha reciente primero.
SELECT * FROM pulperia.v_reservations
ORDER BY creado_en DESC;
SELECT * FROM pulperia.v_reservation_details
WHERE cliente_id = 1
ORDER BY reserva_creada_en DESC, producto;

-- Compras materializadas.
SELECT reserva_id, comprado_en, total
FROM pulperia.compras
ORDER BY comprado_en DESC;
```

El total de `v_reservations` es el valor de las líneas de la reserva, incluso
si esta se canceló; no representa necesariamente dinero cobrado. El valor
contabilizado al comprar queda reflejado también en `compras`.

## Comprobaciones manuales

Los siguientes casos usan los datos demo cargados por `schema.sql`.

### Éxito: varias reservas independientes respetan el máximo individual

El producto `ZAP-MUJ-001` permite hasta 3 unidades por reserva. Esta prueba
inserta dos reservas diferentes de 3 unidades para el mismo cliente; el total
entre reservas es 6 y ambas son válidas. Se revierte al final para no alterar
los datos demo:

```sql
BEGIN;
INSERT INTO pulperia.reservas (reserva_id, codigo, cliente_id, sucursal_id)
VALUES (101, 'TEST-MAX-A', 2, 1), (102, 'TEST-MAX-B', 2, 1);
INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
VALUES (101, 1, 3), (102, 1, 3);
SELECT reserva_id, producto_id, cantidad
FROM pulperia.detalles_reserva
WHERE reserva_id IN (101, 102)
ORDER BY reserva_id;
ROLLBACK;
```

### Éxito: ingreso y aumento de inventario una sola vez

Ejecute en una transacción y compruebe `on_hand` antes y después del `INSERT`.
Al hacer `ROLLBACK` el saldo debe volver al valor previo:

```sql
BEGIN;
SELECT on_hand
FROM pulperia.inventario_sucursal
WHERE sucursal_id = 1 AND producto_id = 1;

WITH nuevo_ingreso AS (
    INSERT INTO pulperia.ingresos_inventario
        (clave_idempotencia, folio, sucursal_id, referencia)
    VALUES
        ('bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb',
         'TEST-INGRESO-001', 1, 'Prueba')
    RETURNING ingreso_id, sucursal_id
)
INSERT INTO pulperia.detalles_ingreso
    (ingreso_id, sucursal_id, producto_id, cantidad, costo_unitario)
SELECT ingreso_id, sucursal_id, 1, 2, 12000.00
FROM nuevo_ingreso;

SELECT on_hand
FROM pulperia.inventario_sucursal
WHERE sucursal_id = 1 AND producto_id = 1;
ROLLBACK;
```

Para comprobar la idempotencia persistente, confirme una recepción y vuelva a
insertar otra cabecera con la misma `clave_idempotencia`: debe fallar por
`UNIQUE` y el inventario no debe volver a incrementarse.

### Errores esperados

Ejecute cada caso por separado. Tras un error dentro de una transacción,
ejecute `ROLLBACK`.

```sql
-- Supera el máximo de 3 unidades por reserva; falla en el detalle.
BEGIN;
INSERT INTO pulperia.reservas (reserva_id, codigo, cliente_id, sucursal_id)
VALUES (103, 'TEST-ERROR-MAX', 2, 1);
INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
VALUES (103, 1, 4);
ROLLBACK;

-- No permite alterar ni eliminar ingresos.
UPDATE pulperia.ingresos_inventario SET referencia = 'alterado'
WHERE ingreso_id = 1;
DELETE FROM pulperia.detalles_ingreso
WHERE ingreso_id = 1 AND producto_id = 1;
TRUNCATE pulperia.ingresos_inventario;

-- No permite modificar saldo directamente desde SQL de aplicación.
UPDATE pulperia.inventario_sucursal SET on_hand = on_hand + 100
WHERE sucursal_id = 1 AND producto_id = 1;

-- No permite alterar la cabecera original ni los detalles de una reserva.
UPDATE pulperia.reservas SET sucursal_id = 2 WHERE reserva_id = 2;
UPDATE pulperia.detalles_reserva SET cantidad = 2
WHERE reserva_id = 2 AND producto_id = 2;
DELETE FROM pulperia.detalles_reserva
WHERE reserva_id = 2 AND producto_id = 2;

-- Una reserva comprada no puede revertirse ni cambiarse a cancelada.
UPDATE pulperia.reservas SET estado = 'RESERVADO' WHERE reserva_id = 1;
UPDATE pulperia.reservas SET estado = 'CANCELADO' WHERE reserva_id = 1;

-- Las compras no admiten insercion manual, cambios ni borrado.
INSERT INTO pulperia.compras (reserva_id, cliente_id, sucursal_id)
VALUES (2, 2, 2);
UPDATE pulperia.compras SET total = 0 WHERE reserva_id = 1;
DELETE FROM pulperia.detalles_compra WHERE reserva_id = 1;
```

### Prueba de existencia mínima e inventario concurrente

En los datos demo, `SAN-NIN-001` tiene 5 unidades en la sucursal del Norte y
una ya reservada. Las siguientes dos reservas de 2 unidades son válidas; la
tercera debe fallar porque solo quedan 0 unidades reservables:

```sql
BEGIN;
INSERT INTO pulperia.reservas (reserva_id, codigo, cliente_id, sucursal_id)
VALUES
    (201, 'TEST-STOCK-A', 1, 2),
    (202, 'TEST-STOCK-B', 1, 2),
    (203, 'TEST-STOCK-C', 1, 2);

INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
VALUES (201, 2, 2), (202, 2, 2);

-- Esperado: ERROR de inventario insuficiente.
INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
VALUES (203, 2, 1);
ROLLBACK;
```

Para validar concurrencia real, ejecute intentos equivalentes simultáneamente
en dos sesiones y confirme que no se confirma una cantidad superior a
`on_hand - reserved_qty - existencia_minima`. PostgreSQL puede abortar una de
las transacciones por deadlock; la operación completa se revierte y puede
reintentarse completa.

### Vencimiento

Use un producto de prueba con `max_reserva_minutos = 1`, asígnele existencias
mediante una recepción y cree una reserva. Antes de un minuto, comprarla debe
ser posible. Después, `SELECT pulperia.expire_reservations(500)` debe pasarla a
`CANCELADO` y devolver todas sus líneas; una compra o una segunda cancelación
de esa reserva debe fallar. No se permite editar manualmente la fecha de
vencimiento para acelerar la prueba.

## Suite de pruebas

Ejecute [`tests.sql`](./tests.sql) después de cargar `schema.sql`. Las pruebas
comprueban ingresos y reservas válidos, rechazo de detalles posteriores a la
confirmación, límites por reserva y existencia mínima, inmutabilidad,
cancelaciones por vencimiento, compras completas, intentos de compra duplicada,
idempotencia de ingresos y permisos. La suite termina con `ROLLBACK`, por lo que
las filas de prueba no permanecen; las secuencias de PostgreSQL sí pueden
avanzar. La prueba de vencimiento espera 61 segundos para que venza un producto
temporal configurado a un minuto.

```powershell
psql "Host=<servidor>;Port=5432;Database=<base>;Username=<usuario>;Password=<contraseña>;SSL Mode=Require" -v ON_ERROR_STOP=1 -f MiPulperiaDeBarrio\Database\tests.sql
```

Ejecute esta suite como propietario del esquema o administrador, pues prueba
también que las barreras de triggers rechazan SQL directo. Para que las
aserciones de privilegios sean ejecutadas, `pulperia_app` debe existir antes
de cargar `schema.sql`; si no existe, esa comprobación se omite.

Ejecute además la prueba del usuario real de aplicación mediante una conexión
con `pulperia_login` (o el rol de conexión equivalente que sea miembro de
`pulperia_app`). La prueba intenta un `UPDATE` directo y espera SQLSTATE `42501`;
está en una transacción que termina con `ROLLBACK`:

```powershell
psql "Host=<servidor>;Port=5432;Database=<base>;Username=pulperia_login;Password=<contraseña>;SSL Mode=Require" -v ON_ERROR_STOP=1 -f MiPulperiaDeBarrio\Database\tests_app_permissions.sql
```

Resultados esperados:

- Ingreso y reserva válidos: se crean sus confirmaciones y los saldos coinciden
  con las cantidades ingresadas y reservadas.
- Agregar detalles después de confirmar, modificar o eliminar registros
  inmutables, y escribir directamente el inventario como propietario: falla con
  SQLSTATE `55000`.
- Superar el máximo por reserva, reservar por debajo de la existencia mínima,
  comprar una reserva vencida o reabrir/cancelar una reserva finalizada: falla
  con el SQLSTATE comprobado por cada aserción (`23514` o `55000`).
- Compra válida: se crea la compra con sus líneas, baja `on_hand` exactamente
  por lo comprado y `reserved_qty` queda liberado. La cancelación automática
  libera únicamente `reserved_qty`; vencer una reserva completa devuelve todas
  sus líneas una sola vez.
- Con `pulperia_app` existente, los permisos de inventario, compras y sellos
  de confirmación no incluyen escritura; los permisos operativos necesarios sí
  están concedidos. El DML de inventario como usuario de aplicación falla con
  SQLSTATE `42501`.
- Sucursales, clientes y productos admiten `SELECT`, `INSERT` y `UPDATE`, pero
  no `DELETE`; las relaciones históricas tienen claves foráneas con
  `ON DELETE RESTRICT`. Para retirarlos del uso se debe poner `activa` o
  `activo` en `false`.

Para comprobar concurrencia, abra dos sesiones `psql` contra la misma base:

1. Cree y confirme una reserva base de 2 unidades de `ZAP-MUJ-001` en la
   sucursal del Norte:

   ```sql
   BEGIN;
   INSERT INTO pulperia.reservas (codigo, cliente_id, sucursal_id)
   VALUES ('CONCURRENCIA-BASE', 1, 2);
   INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
   SELECT reserva_id, 1, 2 FROM pulperia.reservas
   WHERE codigo = 'CONCURRENCIA-BASE';
   COMMIT;
   ```

2. En la sesión A, reserve 3 unidades del mismo producto y mantenga abierta
   la transacción:

   ```sql
   BEGIN;
   INSERT INTO pulperia.reservas (codigo, cliente_id, sucursal_id)
   VALUES ('CONCURRENCIA-A', 1, 2);
   INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
   SELECT reserva_id, 1, 3 FROM pulperia.reservas
   WHERE codigo = 'CONCURRENCIA-A';
   ```

3. En la sesión B, intente reservar otras 3 unidades. El `INSERT` de detalle
   debe esperar por el bloqueo:

   ```sql
   BEGIN;
   INSERT INTO pulperia.reservas (codigo, cliente_id, sucursal_id)
   VALUES ('CONCURRENCIA-B', 2, 2);
   INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad)
   SELECT reserva_id, 1, 3 FROM pulperia.reservas
   WHERE codigo = 'CONCURRENCIA-B';
   ```

4. Confirme A con `COMMIT`. B debe reanudar y fallar con inventario
   insuficiente; ejecute `ROLLBACK` en B.
5. Cancele las dos reservas confirmadas para restituir todo el inventario:

   ```sql
   UPDATE pulperia.reservas
   SET estado = 'CANCELADO'
   WHERE codigo IN ('CONCURRENCIA-A', 'CONCURRENCIA-BASE');
   ```

Estas pruebas concurrentes deben ejecutarse con dos conexiones reales; una
sola sesión no demuestra la espera y serialización entre transacciones.

## Permisos de operación

El script revoca de `PUBLIC` acceso a las tablas, secuencias y funciones. Si
existe el rol `pulperia_app`, le concede lectura de tablas y vistas; inserción y
actualización de `sucursales`, `clientes` y `productos`; inserción de cabeceras
y detalles de ingresos/reservas; y actualización de `reservas.estado`. No le
concede `DELETE` sobre tablas maestras: las filas históricas se conservan y se
desactivan mediante `activa`/`activo`. Las claves foráneas con
`ON DELETE RESTRICT` siguen protegiendo las referencias existentes. También
revoca permisos de creación en el esquema. Los triggers que cambian inventario
y materializan compras son `SECURITY DEFINER`;
por ello la aplicación **no recibe permisos de escritura** sobre
`inventario_sucursal`, `compras` ni `detalles_compra`. El script revoca
explícitamente `INSERT`, `UPDATE`, `DELETE` y `TRUNCATE` sobre
`inventario_sucursal`; `pg_trigger_depth()` en el trigger es una defensa
adicional, no sustituye los permisos. Las funciones internas de los triggers
son `SECURITY DEFINER`, propiedad del rol que instala el esquema y tienen
`search_path` fijo. Las escrituras derivadas corren con los privilegios de ese
propietario, no con permisos directos de escritura concedidos a la aplicación.
El trigger que valida cambios de `existencia_minima` también usa ese contexto
para bloquear y consultar el inventario de forma segura; por eso `pulperia_app`
puede mantener el producto sin recibir permisos `UPDATE` sobre el inventario.

El esquema no crea roles globales de PostgreSQL, pues eso requiere privilegios
de administración del servidor. Si el rol aún no existe, créelo con la cuenta
administradora antes de ejecutar el esquema y luego aplique `schema.sql`:

```sql
CREATE ROLE pulperia_app NOLOGIN;
CREATE ROLE pulperia_login LOGIN;
GRANT pulperia_app TO pulperia_login;
```

Asigne una contraseña al rol de conexión con `\password pulperia_login` en
`psql`, o use el mecanismo de secretos del entorno. Si el rol de conexión ya
existe, omita su `CREATE ROLE` y asígnele `pulperia_app`. No convierta a la
cuenta de la aplicación en propietaria del esquema ni le dé permisos DDL,
`TRUNCATE`, superusuario o membresías que hereden escrituras sobre las tablas
protegidas. El propietario o un superusuario siempre puede desactivar triggers
o cambiar el esquema; ninguna regla dentro de la misma base puede impedirlo.

Conectado como el rol de la aplicación, compruebe primero los privilegios:

```sql
SELECT
    has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'INSERT')
        AS puede_insertar_inventario,
    has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'UPDATE')
        AS puede_actualizar_inventario,
    has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'DELETE')
        AS puede_eliminar_inventario;
```

Los tres resultados esperados son `false`. Pruebe también el rechazo efectivo
de DML; cada sentencia debe fallar con `permission denied` (SQLSTATE `42501`)
antes de modificar datos:

```sql
INSERT INTO pulperia.inventario_sucursal
    (sucursal_id, producto_id, on_hand, reserved_qty)
VALUES (1, 1, 1, 0);

UPDATE pulperia.inventario_sucursal
SET on_hand = on_hand + 1
WHERE sucursal_id = 1 AND producto_id = 1;

DELETE FROM pulperia.inventario_sucursal
WHERE sucursal_id = 1 AND producto_id = 1;

TRUNCATE pulperia.inventario_sucursal;
```

El usuario de aplicación puede operar los catálogos y crear ingresos/reservas
dentro de las restricciones existentes. Puede cambiar el estado de reserva
porque es necesario para comprar; no se debe exponer esa capacidad como opción
de cancelación manual para clientes. El servicio de vencimientos invoca
`expire_reservations`; los triggers realizan las escrituras internas en
inventario y compras dentro de esas mismas transacciones.
