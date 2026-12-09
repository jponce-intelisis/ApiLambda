-- Paso 1 de la prueba cruzada: PostgreSQL cifra cada caso con fn_encrypt_credentials (la clave fija de la
-- constante v_clave), comprueba que él mismo lo descifra (PostgreSQL → PostgreSQL) y
-- escribe los MISMOS mensajes en el archivo :salida para que C# y PHP los descifren.
--
--   psql -X -v ON_ERROR_STOP=1 -v salida=/ruta/sin/espacios/postgresql.json -f cifrar-postgresql.sql
--
-- No muestra la clave.
\set ON_ERROR_STOP on
\pset tuples_only on
\pset format unaligned
\ir casos.sql

CREATE TEMP TABLE mensajes AS
SELECT nombre, credenciales, fn_encrypt_credentials(credenciales) AS cifrado
  FROM casos;

SELECT count(*) AS total,
       count(*) FILTER (WHERE fn_decrypt_credentials(cifrado) = credenciales
                          AND fn_decrypt_credentials(cifrado)::text = credenciales::text) AS correctos,
       -- Dos cifrados del mismo JSON nunca coinciden (sal y prefijo aleatorios).
       count(*) FILTER (WHERE fn_encrypt_credentials(credenciales) = cifrado) AS repetidos
  FROM mensajes \gset

\echo 'PostgreSQL descifra PostgreSQL:' :correctos/:total
SELECT :correctos = :total AND :repetidos = 0 AS pg_correcto \gset
\if :pg_correcto
\else
    DO $$ BEGIN RAISE EXCEPTION 'PostgreSQL no descifró sus propios mensajes o repitió un cifrado.'; END $$;
\endif

\o :salida
SELECT json_agg(json_build_object('nombre', nombre, 'credenciales', credenciales::text, 'cifrado', cifrado) ORDER BY nombre)
  FROM mensajes;
\o
