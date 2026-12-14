-- =============================================================================
-- Deja las extensiones http, pgcrypto y pgjwt en el esquema dbo.
--
--   - pgcrypto es reubicable: se mueve con ALTER EXTENSION ... SET SCHEMA (no se
--     desinstala).
--   - http no es reubicable: se desinstala de su esquema actual y se instala en dbo.
--   - pgjwt no es reubicable y llama a <esquema>.hmac de pgcrypto con el esquema
--     escrito en sus funciones: se reinstala en dbo junto con pgcrypto, en el mismo
--     paso, para que no quede apuntando a public.hmac.
--   - Agrega dbo al final del search_path de la base, para que las funciones de
--     public que llaman a http_post o pgp_sym_encrypt sin esquema las sigan
--     encontrando. Rige para las sesiones nuevas.
--
-- Cada paso captura sus errores y solo emite un WARNING: el script maestro no se
-- detiene. Si un paso falla, ese paso queda como estaba.
--
-- Rollback manual (sesión nueva):
--   DROP EXTENSION IF EXISTS pgjwt;
--   ALTER EXTENSION pgcrypto SET SCHEMA public;
--   CREATE EXTENSION IF NOT EXISTS pgjwt WITH SCHEMA public;
--   DROP EXTENSION IF EXISTS http;  CREATE EXTENSION http WITH SCHEMA public;
--   ALTER DATABASE <base> RESET search_path;
-- =============================================================================

-- pgcrypto (y pgjwt, que depende de ella)
DO $$
DECLARE
    v_esquema text;
    v_pgjwt   boolean;
BEGIN
    IF to_regnamespace('dbo') IS NULL THEN
        RAISE WARNING 'No existe el esquema dbo en la base %. Se omite pgcrypto.', current_database();
        RETURN;
    END IF;

    SELECT n.nspname INTO v_esquema
      FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
     WHERE e.extname = 'pgcrypto';

    IF v_esquema = 'dbo' THEN
        RAISE NOTICE 'Extension pgcrypto ya instalada en dbo';
    ELSIF v_esquema IS NOT NULL THEN
        v_pgjwt := EXISTS (SELECT 1 FROM pg_extension WHERE extname = 'pgjwt');
        IF v_pgjwt THEN
            DROP EXTENSION pgjwt;
        END IF;
        ALTER EXTENSION pgcrypto SET SCHEMA dbo;
        RAISE NOTICE 'Extension pgcrypto movida de % a dbo', v_esquema;
        IF v_pgjwt THEN
            CREATE EXTENSION pgjwt WITH SCHEMA dbo;
            RAISE NOTICE 'Extension pgjwt reinstalada en dbo';
        END IF;
    ELSIF EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = 'pgcrypto') THEN
        CREATE EXTENSION pgcrypto WITH SCHEMA dbo;
        RAISE NOTICE 'Extension pgcrypto instalada en dbo';
    ELSE
        RAISE WARNING 'Extension pgcrypto no disponible en el servidor. Se omite su instalacion.';
    END IF;
EXCEPTION
    WHEN OTHERS THEN
        RAISE WARNING 'No fue posible dejar pgcrypto en dbo (sin cambios): %', SQLERRM;
END;
$$;

-- pgjwt: si no estaba instalada no se instala; si quedó fuera de dbo se reinstala.
DO $$
DECLARE
    v_esquema text;
BEGIN
    SELECT n.nspname INTO v_esquema
      FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
     WHERE e.extname = 'pgjwt';

    IF v_esquema IS NOT NULL AND v_esquema <> 'dbo' AND to_regnamespace('dbo') IS NOT NULL THEN
        DROP EXTENSION pgjwt;
        CREATE EXTENSION pgjwt WITH SCHEMA dbo;
        RAISE NOTICE 'Extension pgjwt movida de % a dbo', v_esquema;
    END IF;
EXCEPTION
    WHEN OTHERS THEN
        RAISE WARNING 'No fue posible dejar pgjwt en dbo (sin cambios): %', SQLERRM;
END;
$$;

-- http
-- Las funciones que reciben o devuelven tipos de http (p. ej. crmmetamotivo(http_response))
-- impiden el DROP EXTENSION: se respaldan, se eliminan, se reinstala http en dbo y
-- se vuelven a crear con los tipos en dbo, con su dueño, permisos y comentario.
-- Todo el bloque es atómico: si algo falla, http y esas funciones quedan como estaban.
DO $$
DECLARE
    v_esquema     text;
    v_path        text := current_setting('search_path');
    v_funciones   jsonb := '[]';
    v_f           jsonb;
    v_oid         oid;
    v_firma       text;
    v_cabecera    text;
    v_acl         record;
BEGIN
    IF to_regnamespace('dbo') IS NULL THEN
        RAISE WARNING 'No existe el esquema dbo en la base %. Se omite http.', current_database();
        RETURN;
    END IF;

    SELECT n.nspname INTO v_esquema
      FROM pg_extension e JOIN pg_namespace n ON n.oid = e.extnamespace
     WHERE e.extname = 'http';

    IF v_esquema = 'dbo' THEN
        RAISE NOTICE 'Extension http ya instalada en dbo';
    ELSIF v_esquema IS NOT NULL THEN
        -- search_path vacío: pg_get_functiondef escribe los tipos con su esquema.
        PERFORM set_config('search_path', '', true);

        -- Funciones (fuera de la extensión) que usan un tipo de http en su firma.
        SELECT coalesce(jsonb_agg(jsonb_build_object(
                   'firma',      p.oid::regprocedure::text,
                   'definicion', pg_get_functiondef(p.oid),
                   'dueno',      p.proowner::regrole::text,
                   'acl',        p.proacl::text[],
                   'comentario', obj_description(p.oid, 'pg_proc'))), '[]')
          INTO v_funciones
          FROM pg_proc p
         WHERE p.prokind = 'f'
           AND NOT EXISTS (SELECT 1 FROM pg_depend x WHERE x.classid = 'pg_proc'::regclass AND x.objid = p.oid AND x.deptype = 'e')
           AND EXISTS (SELECT 1
                         FROM pg_depend d
                         JOIN pg_depend t ON t.classid = 'pg_type'::regclass AND t.objid = d.refobjid AND t.deptype = 'e'
                        WHERE d.classid = 'pg_proc'::regclass AND d.objid = p.oid
                          AND d.refclassid = 'pg_type'::regclass
                          AND t.refobjid = (SELECT oid FROM pg_extension WHERE extname = 'http'));

        FOR v_f IN SELECT * FROM jsonb_array_elements(v_funciones) LOOP
            EXECUTE format('DROP FUNCTION %s', v_f ->> 'firma');
        END LOOP;

        DROP EXTENSION http;
        CREATE EXTENSION http WITH SCHEMA dbo;

        FOR v_f IN SELECT * FROM jsonb_array_elements(v_funciones) LOOP
            -- Solo cambia el esquema de los tipos de http en la cabecera (antes de
            -- la línea AS $function$); el cuerpo queda igual.
            v_cabecera := split_part(v_f ->> 'definicion', E'\nAS ', 1);
            EXECUTE regexp_replace(v_cabecera,
                        format('\m%s\.(http_response|http_request|http_header|http_method|content_type)\M', v_esquema),
                        'dbo.\1', 'g')
                 || substr(v_f ->> 'definicion', length(v_cabecera) + 1);

            v_firma := regexp_replace(v_f ->> 'firma',
                        format('\m%s\.(http_response|http_request|http_header|http_method|content_type)\M', v_esquema),
                        'dbo.\1', 'g');
            v_oid := to_regprocedure(v_firma);

            EXECUTE format('ALTER FUNCTION %s OWNER TO %s', v_oid::regprocedure, v_f ->> 'dueno');
            IF v_f -> 'acl' <> 'null'::jsonb THEN
                EXECUTE format('REVOKE ALL ON FUNCTION %s FROM PUBLIC', v_oid::regprocedure);
                FOR v_acl IN
                    SELECT a.grantee, a.privilege_type, a.is_grantable
                      FROM aclexplode((SELECT array_agg(x::aclitem) FROM jsonb_array_elements_text(v_f -> 'acl') x)) a
                LOOP
                    EXECUTE format('GRANT %s ON FUNCTION %s TO %s%s', v_acl.privilege_type, v_oid::regprocedure,
                                   CASE WHEN v_acl.grantee = 0 THEN 'PUBLIC' ELSE v_acl.grantee::regrole::text END,
                                   CASE WHEN v_acl.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END);
                END LOOP;
            END IF;
            IF v_f ->> 'comentario' IS NOT NULL THEN
                EXECUTE format('COMMENT ON FUNCTION %s IS %L', v_oid::regprocedure, v_f ->> 'comentario');
            END IF;
            RAISE NOTICE 'Funcion % recreada con los tipos de http en dbo', v_oid::regprocedure;
        END LOOP;

        PERFORM set_config('search_path', v_path, true);
        RAISE NOTICE 'Extension http reinstalada de % a dbo', v_esquema;
    ELSIF EXISTS (SELECT 1 FROM pg_available_extensions WHERE name = 'http') THEN
        CREATE EXTENSION http WITH SCHEMA dbo;
        RAISE NOTICE 'Extension http instalada en dbo';
    ELSE
        RAISE WARNING 'Extension http no disponible en el servidor. Se omite su instalacion.';
    END IF;
EXCEPTION
    WHEN OTHERS THEN
        PERFORM set_config('search_path', v_path, true);
        RAISE WARNING 'No fue posible dejar http en dbo (sin cambios): %', SQLERRM;
END;
$$;

-- search_path de la base: agrega dbo al final si no está.
DO $$
DECLARE
    v_actual text;
BEGIN
    IF to_regnamespace('dbo') IS NULL THEN
        RETURN;
    END IF;

    SELECT substr(c, length('search_path=') + 1) INTO v_actual
      FROM pg_db_role_setting s
      JOIN pg_database d ON d.oid = s.setdatabase
     CROSS JOIN LATERAL unnest(s.setconfig) AS c
     WHERE d.datname = current_database() AND s.setrole = 0 AND c LIKE 'search_path=%';

    v_actual := coalesce(v_actual, '"$user", public');

    IF v_actual ~* '(^|,)\s*"?dbo"?\s*(,|$)' THEN
        RAISE NOTICE 'El search_path de la base ya incluye dbo: %', v_actual;
    ELSE
        EXECUTE format('ALTER DATABASE %I SET search_path = %s, dbo', current_database(), v_actual);
        RAISE NOTICE 'search_path de la base: %, dbo (sesiones nuevas)', v_actual;
    END IF;
EXCEPTION
    WHEN OTHERS THEN
        RAISE WARNING 'No fue posible agregar dbo al search_path de la base: %', SQLERRM;
END;
$$;
