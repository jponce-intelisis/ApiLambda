-- =============================================================================
--   Cifrado simétrico OpenPGP 
--
--   EncriptaCredenciales(jsonb) -> text   Base64 de un mensaje OpenPGP
--                                           (pgp_sym_encrypt, AES-256, MDC).
--   DesencriptaCredenciales(text)  -> jsonb  Operación inversa, para diagnóstico
--                                           y pruebas de interoperabilidad.
--
-- Formato del mensaje (lo esperan la API .NET y la versión PHP):
--   - Paquete SKESK (tag 3) sin clave de sesión cifrada: S2K iterado y con sal
--     (s2k-mode=3) con SHA-1, número de iteraciones aleatorio de pgcrypto.
--   - Paquete de datos cifrados con protección de integridad (tag 18, MDC
--     SHA-1), AES-256 en modo CFB de OpenPGP.
--   - Paquete literal de texto ('t') con el JSON en UTF-8, sin compresión.
--   - Base64 sin saltos de línea.
--

-- Clave compartida (ADR-023):
--   Escrita directamente en fn_encrypt_credentials (constante v_clave); no se
--   guarda en ninguna tabla, esquema ni archivo. fn_decrypt_credentials tiene
--   una copia idéntica. Es la misma de la API .NET 


DO $$
DECLARE
    v_esquema text;
BEGIN
    SELECT n.nspname INTO v_esquema
    FROM pg_extension e
    JOIN pg_namespace n ON n.oid = e.extnamespace
    WHERE e.extname = 'pgcrypto';

    IF v_esquema IS NOT NULL THEN
        IF v_esquema <> 'dbo' THEN
            RAISE WARNING 'La extension pgcrypto ya esta instalada en el esquema % y no en dbo.', v_esquema;
        ELSE
            RAISE NOTICE 'Extension pgcrypto ya instalada en dbo';
        END IF;
    ELSIF EXISTS (
        SELECT 1
        FROM pg_available_extensions
        WHERE name = 'pgcrypto'
    ) THEN
        CREATE EXTENSION pgcrypto WITH SCHEMA dbo;
        RAISE NOTICE 'Extension pgcrypto instalada en dbo';
    ELSE
        RAISE WARNING 'Extension pgcrypto no disponible en el servidor. Se omite su instalacion.';
    END IF;

EXCEPTION
    WHEN OTHERS THEN
        RAISE WARNING 'No fue posible instalar pgcrypto: %', SQLERRM;
END;
$$;




CREATE OR REPLACE FUNCTION dbo.EncriptaCredenciales(
    p_credentials jsonb
)
RETURNS text
LANGUAGE plpgsql
VOLATILE
-- pgp_sym_encrypt se busca en dbo (o todavía en public), sin depender del
-- search_path de la sesión.
SET search_path = pg_catalog, dbo, public
AS $$
DECLARE
    -- Clave compartida fija (ADR-023): la misma que fn_decrypt_credentials,
    -- ClaveCredenciales.Valor (.NET) y CLAVE_CREDENCIALES (PHP).
    v_clave constant text := 'kidNckto7DD0ASLPATlK086wqwGw6yqLs9VR+ixRHUwRb6KkrOrOIaSUEX0tXOx/';
BEGIN
    IF p_credentials IS NULL OR jsonb_typeof(p_credentials) <> 'object' THEN
        RAISE EXCEPTION 'Las credenciales deben ser un objeto JSON.';
    END IF;

    -- jsonb::text es la serialización canónica de jsonb: el mismo objeto siempre
    -- produce el mismo texto. La sal y el IV aleatorios hacen que cada mensaje
    -- cifrado sea distinto. encode() corta el Base64 cada 76 caracteres.
    RETURN translate(
        encode(
            pgp_sym_encrypt(
                p_credentials::text,
                v_clave,
                'cipher-algo=aes256, compress-algo=0, s2k-mode=3, s2k-digest-algo=sha1, disable-mdc=0'),
            'base64'),
        E'\n', '');
END;
$$;

COMMENT ON FUNCTION dbo.EncriptaCredenciales(jsonb) IS
    'Cifra un objeto JSON de credenciales con pgp_sym_encrypt (AES-256, MDC) y la clave compartida fija; devuelve el mensaje OpenPGP en Base64.';






-- CREATE OR REPLACE FUNCTION dbo.DesencriptaCredenciales(
--     p_credentials text
-- )
-- RETURNS jsonb
-- LANGUAGE plpgsql
-- VOLATILE
-- AS $$
-- DECLARE
--     -- Misma clave que fn_encrypt_credentials.
--     v_clave    constant text := 'kidNckto7DD0ASLPATlK086wqwGw6yqLs9VR+ixRHUwRb6KkrOrOIaSUEX0tXOx/';
--     v_mensaje  bytea;
--     v_datos    bytea;
--     v_texto    text;
--     v_posicion integer := 0;
--     v_cabecera integer;
--     v_etiqueta integer;
--     v_longitud integer;
--     v_algoritmo integer;
-- BEGIN
--     BEGIN
--         v_mensaje := decode(p_credentials, 'base64');
--     EXCEPTION WHEN OTHERS THEN
--         RAISE EXCEPTION 'Las credenciales cifradas no son Base64 válido.';
--     END;
--     BEGIN
--         FOR i IN 1..2 LOOP
--             v_cabecera := get_byte(v_mensaje, v_posicion);
--             IF v_cabecera & 192 = 192 THEN
--                 v_etiqueta := v_cabecera & 63;
--                 v_longitud := get_byte(v_mensaje, v_posicion + 1);
--                 v_posicion := v_posicion + 2;
--                 IF v_longitud BETWEEN 192 AND 223 THEN
--                     v_longitud := ((v_longitud - 192) << 8) + get_byte(v_mensaje, v_posicion) + 192;
--                     v_posicion := v_posicion + 1;
--                 ELSIF v_longitud = 255 THEN
--                     v_longitud := (get_byte(v_mensaje, v_posicion) << 24) + (get_byte(v_mensaje, v_posicion + 1) << 16)
--                                 + (get_byte(v_mensaje, v_posicion + 2) << 8) + get_byte(v_mensaje, v_posicion + 3);
--                     v_posicion := v_posicion + 4;
--                 ELSIF v_longitud >= 224 THEN
--                     v_longitud := NULL;  -- longitud parcial: solo válida en el paquete de datos.
--                 END IF;
--             ELSIF v_cabecera & 192 = 128 THEN
--                 v_etiqueta := (v_cabecera >> 2) & 15;
--                 CASE v_cabecera & 3
--                     WHEN 0 THEN v_longitud := get_byte(v_mensaje, v_posicion + 1); v_posicion := v_posicion + 2;
--                     WHEN 1 THEN v_longitud := (get_byte(v_mensaje, v_posicion + 1) << 8) + get_byte(v_mensaje, v_posicion + 2); v_posicion := v_posicion + 3;
--                     WHEN 2 THEN v_longitud := (get_byte(v_mensaje, v_posicion + 1) << 24) + (get_byte(v_mensaje, v_posicion + 2) << 16)
--                                             + (get_byte(v_mensaje, v_posicion + 3) << 8) + get_byte(v_mensaje, v_posicion + 4); v_posicion := v_posicion + 5;
--                     ELSE v_longitud := NULL; v_posicion := v_posicion + 1;
--                 END CASE;
--             ELSE
--                 RAISE EXCEPTION USING ERRCODE = 'data_exception';
--             END IF;
--             IF i = 1 THEN
--                 -- SKESK v4: versión (4), algoritmo simétrico, S2K...
--                 IF v_etiqueta <> 3 OR v_longitud IS NULL OR get_byte(v_mensaje, v_posicion) <> 4 THEN
--                     RAISE EXCEPTION USING ERRCODE = 'data_exception';
--                 END IF;
--                 v_algoritmo := get_byte(v_mensaje, v_posicion + 1);
--                 v_posicion := v_posicion + v_longitud;
--             ELSIF v_etiqueta <> 18 THEN
--                 RAISE EXCEPTION USING ERRCODE = 'data_exception';
--             END IF;
--         END LOOP;
--     EXCEPTION WHEN OTHERS THEN
--         RAISE EXCEPTION 'Las credenciales cifradas no son un mensaje OpenPGP simétrico con protección de integridad (MDC).';
--     END;
--     IF v_algoritmo <> 9 THEN
--         RAISE EXCEPTION 'Las credenciales cifradas no usan AES-256.';
--     END IF;
--     BEGIN
--         -- _bytea acepta mensajes con paquete literal de texto ('t', 'u') o
--         -- binario ('b'), como los que producen otras bibliotecas OpenPGP.
--         v_datos := pgp_sym_decrypt_bytea(v_mensaje, v_clave, 'expect-cipher-algo=aes256, expect-disable-mdc=0');
--     EXCEPTION WHEN OTHERS THEN
--         RAISE EXCEPTION 'No se pudieron descifrar las credenciales: clave incorrecta o mensaje alterado.';
--     END;
--     BEGIN
--         v_texto := convert_from(v_datos, 'UTF8');
--         RETURN v_texto::jsonb;
--     EXCEPTION WHEN OTHERS THEN
--         RAISE EXCEPTION 'Las credenciales descifradas no son un JSON UTF-8 válido.';
--     END;
-- END;
-- $$;
-- COMMENT ON FUNCTION fn_decrypt_credentials(text) IS
--     'Descifra el Base64 producido por fn_encrypt_credentials (o por un cliente compatible). Para diagnóstico y pruebas de interoperabilidad.';
--