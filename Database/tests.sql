-- Suite de regresion para ejecutar despues de schema.sql.
-- Todo se revierte al final; la prueba de vencimiento espera 61 segundos.

BEGIN;
SET LOCAL search_path TO pulperia, public;

CREATE TEMP TABLE test_ids (
    nombre text PRIMARY KEY,
    id bigint NOT NULL
) ON COMMIT DROP;

CREATE FUNCTION pg_temp.assert_error(
    p_sql text,
    p_sqlstate text,
    p_description text
)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    v_sqlstate text;
BEGIN
    BEGIN
        EXECUTE p_sql;
    EXCEPTION WHEN OTHERS THEN
        GET STACKED DIAGNOSTICS v_sqlstate = RETURNED_SQLSTATE;
        IF v_sqlstate = p_sqlstate THEN
            RETURN;
        END IF;
        RAISE EXCEPTION 'Prueba "%": se esperaba SQLSTATE %, se obtuvo %.',
            p_description, p_sqlstate, v_sqlstate;
    END;

    RAISE EXCEPTION 'Prueba "%": no se produjo el error SQLSTATE esperado %.',
        p_description, p_sqlstate;
END;
$$;

-- Inserciones válidas: ingreso, producto de vencimiento y reserva con detalle.
DO $$
DECLARE
    v_producto bigint;
    v_ingreso bigint;
    v_reserva bigint;
BEGIN
    INSERT INTO productos
        (codigo, nombre, categoria, precio, max_reserva_unidades,
         max_reserva_minutos, existencia_minima)
    VALUES
        ('TEST-EXPIRY-PRODUCT', 'Producto temporal de prueba', 'Pruebas',
         100.00, 2, 1, 0)
    RETURNING producto_id INTO v_producto;

    INSERT INTO ingresos_inventario
        (clave_idempotencia, folio, sucursal_id, referencia)
    VALUES
        ('dddddddd-dddd-4ddd-8ddd-dddddddddddd',
         'TEST-EXPIRY-INGRESO', 3, 'Fixture de pruebas')
    RETURNING ingreso_id INTO v_ingreso;

    INSERT INTO detalles_ingreso
        (ingreso_id, sucursal_id, producto_id, cantidad, costo_unitario)
    VALUES (v_ingreso, 3, v_producto, 2, 50.00);

    INSERT INTO reservas (codigo, cliente_id, sucursal_id)
    VALUES ('TEST-EXPIRY-RESERVA', 1, 3)
    RETURNING reserva_id INTO v_reserva;

    INSERT INTO detalles_reserva (reserva_id, producto_id, cantidad)
    VALUES (v_reserva, v_producto, 1);

    INSERT INTO pg_temp.test_ids (nombre, id)
    VALUES ('producto_vencimiento', v_producto),
           ('ingreso_vencimiento', v_ingreso),
           ('reserva_vencimiento', v_reserva);
END;
$$;

-- Fuerza la confirmacion transaccional de las inserciones anteriores.
SET CONSTRAINTS trg_ingreso_requiere_detalles,
                trg_reserva_requiere_detalles IMMEDIATE;
SET CONSTRAINTS trg_ingreso_requiere_detalles,
                trg_reserva_requiere_detalles DEFERRED;

DO $$
DECLARE
    v_producto bigint;
    v_ingreso bigint;
    v_reserva bigint;
BEGIN
    SELECT id INTO v_producto FROM pg_temp.test_ids
     WHERE nombre = 'producto_vencimiento';
    SELECT id INTO v_ingreso FROM pg_temp.test_ids
     WHERE nombre = 'ingreso_vencimiento';
    SELECT id INTO v_reserva FROM pg_temp.test_ids
     WHERE nombre = 'reserva_vencimiento';

    IF NOT EXISTS (
        SELECT 1 FROM ingresos_confirmaciones WHERE ingreso_id = v_ingreso
    ) THEN
        RAISE EXCEPTION 'No se creo la confirmacion del ingreso.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM reservas_confirmaciones WHERE reserva_id = v_reserva
    ) THEN
        RAISE EXCEPTION 'No se creo la confirmacion de la reserva.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM inventario_sucursal
         WHERE sucursal_id = 3 AND producto_id = v_producto
    )
       OR (SELECT on_hand FROM inventario_sucursal
            WHERE sucursal_id = 3 AND producto_id = v_producto) IS DISTINCT FROM 2
       OR (SELECT reserved_qty FROM inventario_sucursal
            WHERE sucursal_id = 3 AND producto_id = v_producto) IS DISTINCT FROM 1 THEN
        RAISE EXCEPTION 'El inventario inicial de prueba no coincide.';
    END IF;
END;
$$;

-- Las cabeceras y lineas confirmadas rechazan inserciones posteriores.
SELECT pg_temp.assert_error(
    format(
        'INSERT INTO pulperia.detalles_ingreso (ingreso_id, sucursal_id, producto_id, cantidad) VALUES (%s, 3, %s, 1)',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'ingreso_vencimiento'),
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'producto_vencimiento')
    ),
    '55000',
    'no agregar detalle a ingreso confirmado'
);

SELECT pg_temp.assert_error(
    format(
        'INSERT INTO pulperia.detalles_reserva (reserva_id, producto_id, cantidad) VALUES (%s, %s, 1)',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'reserva_vencimiento'),
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'producto_vencimiento')
    ),
    '55000',
    'no agregar detalle a reserva confirmada'
);

DO $$
DECLARE
    v_reserva bigint;
    v_sqlstate text;
    v_error_detectado boolean := false;
BEGIN
    BEGIN
        INSERT INTO reservas (codigo, cliente_id, sucursal_id)
        VALUES ('TEST-MAX-ERROR', 1, 1)
        RETURNING reserva_id INTO v_reserva;

        INSERT INTO detalles_reserva (reserva_id, producto_id, cantidad)
        VALUES (v_reserva, 1, 4);
    EXCEPTION WHEN OTHERS THEN
        GET STACKED DIAGNOSTICS v_sqlstate = RETURNED_SQLSTATE;
        IF v_sqlstate <> '23514' THEN
            RAISE;
        END IF;
        v_error_detectado := true;
    END;

    IF NOT v_error_detectado THEN
        RAISE EXCEPTION 'No se rechazo el exceso del maximo por reserva.';
    END IF;
END;
$$;

-- Tres reservas individuales llevan el producto hasta su existencia minima.
-- Una cuarta unidad debe rechazarse y el savepoint debe revertir todo el caso.
DO $$
DECLARE
    v_reserva bigint;
    v_veces integer;
    v_fallo_en integer;
    v_sqlstate text;
BEGIN
    BEGIN
        FOR v_veces IN 1..4 LOOP
            INSERT INTO reservas (codigo, cliente_id, sucursal_id)
            VALUES (format('TEST-MIN-STOCK-%s', v_veces), 1, 1)
            RETURNING reserva_id INTO v_reserva;

            INSERT INTO detalles_reserva (reserva_id, producto_id, cantidad)
            VALUES (v_reserva, 1, CASE WHEN v_veces < 4 THEN 3 ELSE 1 END);
        END LOOP;
    EXCEPTION WHEN OTHERS THEN
        GET STACKED DIAGNOSTICS v_sqlstate = RETURNED_SQLSTATE;
        IF v_sqlstate <> '23514' THEN
            RAISE;
        END IF;
        v_fallo_en := v_veces;
    END;

    IF v_fallo_en IS DISTINCT FROM 4 THEN
        RAISE EXCEPTION 'No se rechazo la unidad que invadia la existencia minima.';
    END IF;
END;
$$;

-- Modificaciones y eliminaciones de registros inmutables.
SELECT pg_temp.assert_error(
    'UPDATE pulperia.ingresos_inventario SET referencia = ''alterada'' WHERE ingreso_id = 1',
    '55000',
    'no modificar ingreso'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.detalles_ingreso WHERE ingreso_id = 1 AND producto_id = 1',
    '55000',
    'no eliminar detalle de ingreso'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.ingresos_inventario WHERE ingreso_id = 1',
    '55000',
    'no eliminar ingreso'
);
SELECT pg_temp.assert_error(
    'INSERT INTO pulperia.ingresos_inventario (clave_idempotencia, folio, sucursal_id) VALUES (''11111111-1111-4111-8111-111111111111'', ''TEST-IDEMPOTENCIA-REPETIDA'', 1)',
    '23505',
    'no aplicar dos veces la misma clave de idempotencia'
);
DO $$
BEGIN
    IF (SELECT on_hand FROM inventario_sucursal
         WHERE sucursal_id = 1 AND producto_id = 1) IS DISTINCT FROM 10 THEN
        RAISE EXCEPTION 'El reintento con clave duplicada altero el inventario.';
    END IF;
END;
$$;
SELECT pg_temp.assert_error(
    'INSERT INTO pulperia.ingresos_confirmaciones (ingreso_id) VALUES (1)',
    '55000',
    'no confirmar ingreso manualmente'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.reservas SET sucursal_id = 1 WHERE reserva_id = 2',
    '55000',
    'no modificar cabecera original de reserva'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.detalles_reserva SET cantidad = 2 WHERE reserva_id = 2 AND producto_id = 2',
    '55000',
    'no modificar detalle de reserva'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.detalles_reserva WHERE reserva_id = 2 AND producto_id = 2',
    '55000',
    'no eliminar detalle de reserva'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.reservas WHERE reserva_id = 2',
    '55000',
    'no eliminar cabecera de reserva'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.ingresos_confirmaciones SET confirmado_en = now() WHERE ingreso_id = 1',
    '55000',
    'no modificar confirmacion de ingreso'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.reservas_confirmaciones WHERE reserva_id = 2',
    '55000',
    'no eliminar confirmacion de reserva'
);
SELECT pg_temp.assert_error(
    'INSERT INTO pulperia.reservas_confirmaciones (reserva_id) VALUES (2)',
    '55000',
    'no confirmar reserva manualmente'
);

-- La aplicacion no tiene permisos de escritura al inventario. Aun con el
-- propietario, los triggers bloquean DML directo y TRUNCATE.
SELECT pg_temp.assert_error(
    'INSERT INTO pulperia.inventario_sucursal (sucursal_id, producto_id, on_hand, reserved_qty) VALUES (1, 1, 1, 0)',
    '55000',
    'no insertar inventario directamente'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.inventario_sucursal SET on_hand = on_hand + 1 WHERE sucursal_id = 1 AND producto_id = 1',
    '55000',
    'no actualizar inventario directamente'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.inventario_sucursal WHERE sucursal_id = 1 AND producto_id = 1',
    '55000',
    'no eliminar inventario directamente'
);
SELECT pg_temp.assert_error(
    'TRUNCATE pulperia.inventario_sucursal',
    '55000',
    'no truncar inventario'
);

DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'pulperia_app') THEN
        IF has_table_privilege('pulperia_app', 'pulperia.inventario_sucursal', 'INSERT')
           OR has_table_privilege('pulperia_app', 'pulperia.inventario_sucursal', 'UPDATE')
           OR has_table_privilege('pulperia_app', 'pulperia.inventario_sucursal', 'DELETE')
           OR has_table_privilege('pulperia_app', 'pulperia.inventario_sucursal', 'TRUNCATE')
           OR has_table_privilege('pulperia_app', 'pulperia.compras', 'INSERT')
           OR has_table_privilege('pulperia_app', 'pulperia.detalles_compra', 'INSERT')
           OR has_table_privilege('pulperia_app', 'pulperia.ingresos_confirmaciones', 'INSERT')
           OR has_table_privilege('pulperia_app', 'pulperia.reservas_confirmaciones', 'INSERT')
           OR has_schema_privilege('pulperia_app', 'pulperia', 'CREATE') THEN
            RAISE EXCEPTION 'pulperia_app tiene permisos directos de escritura protegidos.';
        END IF;

        IF NOT has_schema_privilege('pulperia_app', 'pulperia', 'USAGE')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.sucursales', 'SELECT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.sucursales', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.sucursales', 'UPDATE')
           OR has_table_privilege('pulperia_app', 'pulperia.sucursales', 'DELETE')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.clientes', 'SELECT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.clientes', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.clientes', 'UPDATE')
           OR has_table_privilege('pulperia_app', 'pulperia.clientes', 'DELETE')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.productos', 'SELECT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.productos', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.productos', 'UPDATE')
           OR has_table_privilege('pulperia_app', 'pulperia.productos', 'DELETE')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.ingresos_inventario', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.detalles_ingreso', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.reservas', 'INSERT')
           OR NOT has_table_privilege('pulperia_app', 'pulperia.detalles_reserva', 'INSERT')
           OR NOT has_column_privilege('pulperia_app', 'pulperia.reservas', 'estado', 'UPDATE')
           OR NOT has_sequence_privilege(
               'pulperia_app',
               pg_get_serial_sequence('pulperia.reservas', 'reserva_id'),
               'USAGE'
           )
           OR NOT has_function_privilege(
               'pulperia_app',
               'pulperia.expire_reservations(integer)',
               'EXECUTE'
           ) THEN
            RAISE EXCEPTION 'pulperia_app no tiene todos los permisos operativos requeridos.';
        END IF;
    END IF;
END;
$$;

-- Modificaciones y eliminaciones de compras registradas.
SELECT pg_temp.assert_error(
    'UPDATE pulperia.compras SET total = 0 WHERE reserva_id = 1',
    '55000',
    'no modificar compra'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.compras WHERE reserva_id = 1',
    '55000',
    'no eliminar compra'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.detalles_compra SET cantidad = 1 WHERE reserva_id = 1',
    '55000',
    'no modificar detalle de compra'
);
SELECT pg_temp.assert_error(
    'DELETE FROM pulperia.detalles_compra WHERE reserva_id = 1',
    '55000',
    'no eliminar detalle de compra'
);
SELECT pg_temp.assert_error(
    'INSERT INTO pulperia.compras (reserva_id, cliente_id, sucursal_id) VALUES (2, 2, 2)',
    '55000',
    'no crear compra manualmente'
);

-- Comprueba una compra exitosa, materializada completa desde una reserva.
SET CONSTRAINTS trg_reserva_requiere_detalles DEFERRED;
DO $$
DECLARE
    v_reserva bigint;
BEGIN
    INSERT INTO reservas (codigo, cliente_id, sucursal_id)
    VALUES ('TEST-COMPRA-OK', 1, 1)
    RETURNING reserva_id INTO v_reserva;

    INSERT INTO detalles_reserva (reserva_id, producto_id, cantidad)
    VALUES (v_reserva, 1, 1);

    INSERT INTO pg_temp.test_ids (nombre, id)
    VALUES ('reserva_compra', v_reserva);
END;
$$;

SET CONSTRAINTS trg_reserva_requiere_detalles IMMEDIATE;
SET CONSTRAINTS trg_reserva_requiere_detalles DEFERRED;

DO $$
DECLARE
    v_reserva bigint;
BEGIN
    SELECT id INTO v_reserva FROM pg_temp.test_ids
     WHERE nombre = 'reserva_compra';

    UPDATE reservas SET estado = 'COMPRADO' WHERE reserva_id = v_reserva;

    IF NOT EXISTS (
        SELECT 1
          FROM compras c
          JOIN detalles_compra dc ON dc.compra_id = c.compra_id
         WHERE c.reserva_id = v_reserva
    )
       OR (SELECT on_hand FROM inventario_sucursal
            WHERE sucursal_id = 1 AND producto_id = 1) IS DISTINCT FROM 9
       OR (SELECT reserved_qty FROM inventario_sucursal
            WHERE sucursal_id = 1 AND producto_id = 1) IS DISTINCT FROM 0 THEN
        RAISE EXCEPTION 'La compra no materializo sus detalles o no desconto el inventario correctamente.';
    END IF;
END;
$$;

SET CONSTRAINTS trg_compra_requiere_detalles,
                trg_reserva_comprada_requiere_compra IMMEDIATE;

SELECT pg_temp.assert_error(
    format(
        'UPDATE pulperia.reservas SET estado = ''COMPRADO'' WHERE reserva_id = %s',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'reserva_compra')
    ),
    '55000',
    'no comprar la misma reserva dos veces'
);

DO $$
DECLARE
    v_reserva bigint;
BEGIN
    SELECT id INTO v_reserva FROM pg_temp.test_ids
     WHERE nombre = 'reserva_compra';

    IF (SELECT count(*) FROM compras WHERE reserva_id = v_reserva) <> 1
       OR (SELECT on_hand FROM inventario_sucursal
            WHERE sucursal_id = 1 AND producto_id = 1) IS DISTINCT FROM 9
       OR (SELECT reserved_qty FROM inventario_sucursal
            WHERE sucursal_id = 1 AND producto_id = 1) IS DISTINCT FROM 0 THEN
        RAISE EXCEPTION 'El intento de compra duplicada modifico la compra o el inventario.';
    END IF;
END;
$$;

-- No se permiten reversiones de estados finales.
SELECT pg_temp.assert_error(
    'UPDATE pulperia.reservas SET estado = ''RESERVADO'' WHERE reserva_id = 1',
    '23514',
    'no reabrir reserva comprada'
);
SELECT pg_temp.assert_error(
    'UPDATE pulperia.reservas SET estado = ''CANCELADO'' WHERE reserva_id = 1',
    '23514',
    'no cancelar reserva comprada'
);

-- Espera el vencimiento real. Primero intenta comprar mientras sigue RESERVADO;
-- luego ejecuta el vencimiento y comprueba la liberacion.
SELECT pg_sleep(61);

SELECT pg_temp.assert_error(
    format(
        'UPDATE pulperia.reservas SET estado = ''COMPRADO'' WHERE reserva_id = %s',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'reserva_vencimiento')
    ),
    '23514',
    'no comprar reserva vencida aun reservada'
);

SELECT pulperia.expire_reservations(500);

DO $$
DECLARE
    v_producto bigint;
    v_reserva bigint;
BEGIN
    SELECT id INTO v_producto FROM pg_temp.test_ids
     WHERE nombre = 'producto_vencimiento';
    SELECT id INTO v_reserva FROM pg_temp.test_ids
     WHERE nombre = 'reserva_vencimiento';

    IF (SELECT estado FROM reservas WHERE reserva_id = v_reserva)
       IS DISTINCT FROM 'CANCELADO' THEN
        RAISE EXCEPTION 'La reserva vencida no fue cancelada.';
    END IF;

    IF NOT EXISTS (
        SELECT 1 FROM inventario_sucursal
         WHERE sucursal_id = 3 AND producto_id = v_producto
    )
       OR (SELECT on_hand FROM inventario_sucursal
            WHERE sucursal_id = 3 AND producto_id = v_producto) IS DISTINCT FROM 2
       OR (SELECT reserved_qty FROM inventario_sucursal
            WHERE sucursal_id = 3 AND producto_id = v_producto) IS DISTINCT FROM 0 THEN
        RAISE EXCEPTION 'El inventario no se libero exactamente una vez.';
    END IF;
END;
$$;

SELECT pg_temp.assert_error(
    format(
        'UPDATE pulperia.reservas SET estado = ''COMPRADO'' WHERE reserva_id = %s',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'reserva_vencimiento')
    ),
    '23514',
    'no comprar reserva vencida'
);

SELECT pg_temp.assert_error(
    'SELECT pulperia.expire_reservations(0)',
    '22023',
    'rechazar limite de expiracion no positivo'
);

SELECT pg_temp.assert_error(
    format(
        'UPDATE pulperia.reservas SET estado = ''CANCELADO'' WHERE reserva_id = %s',
        (SELECT id FROM pg_temp.test_ids WHERE nombre = 'reserva_vencimiento')
    ),
    '55000',
    'no cancelar de nuevo una reserva ya cancelada'
);

ROLLBACK;
