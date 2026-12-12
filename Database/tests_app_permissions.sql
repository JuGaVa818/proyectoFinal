-- Ejecutar conectado como pulperia_login, miembro de pulperia_app.
-- Verifica los mantenimientos maestros permitidos y protege el inventario.
BEGIN;

DO $$
DECLARE
    v_bloqueado boolean := false;
BEGIN
    UPDATE pulperia.sucursales
       SET direccion = direccion || ' (prueba)'
     WHERE sucursal_id = 1;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'No se pudo actualizar la sucursal de prueba.';
    END IF;

    UPDATE pulperia.clientes
       SET telefono = telefono || '0'
     WHERE cliente_id = 1;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'No se pudo actualizar el cliente de prueba.';
    END IF;

    UPDATE pulperia.productos
       SET existencia_minima = 2
     WHERE producto_id = 1;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'No se pudo actualizar el producto de prueba.';
    END IF;

    IF has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'INSERT')
       OR has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'UPDATE')
       OR has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'DELETE')
       OR has_table_privilege(current_user, 'pulperia.inventario_sucursal', 'TRUNCATE') THEN
        RAISE EXCEPTION 'El usuario de aplicacion tiene permisos de escritura sobre inventario_sucursal.';
    END IF;

    BEGIN
        UPDATE pulperia.inventario_sucursal
           SET on_hand = on_hand + 1
         WHERE sucursal_id = 1 AND producto_id = 1;
    EXCEPTION WHEN insufficient_privilege THEN
        v_bloqueado := true;
    END;

    IF NOT v_bloqueado THEN
        RAISE EXCEPTION 'Se esperaba permission denied al modificar el inventario.';
    END IF;

    RAISE NOTICE 'OK: pulperia_app no puede modificar inventario directamente (SQLSTATE 42501).';
END;
$$;

ROLLBACK;
