-- Paso 3 de la prueba cruzada: PostgreSQL descifra con fn_decrypt_credentials los mensajes cifrados por C#
-- (BouncyCastle) y PHP (openpgp-php). Lee de la entrada estándar líneas «origen<TAB>nombre<TAB>Base64».
--
--   cat csharp.tsv php.tsv | psql -X -v ON_ERROR_STOP=1 -f descifrar-postgresql.sql
\set ON_ERROR_STOP on
\pset tuples_only on
\pset format unaligned
\ir casos.sql

CREATE TEMP TABLE externos (origen text NOT NULL, nombre text NOT NULL, cifrado text NOT NULL);
\copy externos FROM pstdin

-- fn_decrypt_credentials lanza una excepción si no puede descifrar (y la prueba se detiene).
CREATE TEMP TABLE resultados AS
SELECT e.origen, e.nombre,
       fn_decrypt_credentials(e.cifrado) = c.credenciales
           AND fn_decrypt_credentials(e.cifrado)::text = c.credenciales::text AS correcto
  FROM externos e
  JOIN casos c USING (nombre);

SELECT format('PostgreSQL descifra %s: %s/%s', origen, count(*) FILTER (WHERE correcto), count(*))
  FROM resultados
 GROUP BY origen
 ORDER BY origen;

SELECT (SELECT count(*) FROM resultados WHERE correcto) = 2 * (SELECT count(*) FROM casos)
       AND (SELECT count(*) FROM externos) = 2 * (SELECT count(*) FROM casos) AS todo_correcto \gset
\if :todo_correcto
\else
    DO $$ BEGIN RAISE EXCEPTION 'PostgreSQL no descifró todos los mensajes de C# y PHP.'; END $$;
\endif
