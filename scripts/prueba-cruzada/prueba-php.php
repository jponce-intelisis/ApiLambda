<?php

// Paso 2 (PHP) de la prueba cruzada de cifrado de credenciales (ADR-022):
//
//   PHPAPI_DIR=/ruta/phpApi php scripts/prueba-cruzada/prueba-php.php postgresql.json php.tsv
//
// 1. Descifra con descifrarCredenciales() de ApiLambda PHP (nucleo/Credenciales.php, openpgp-php) los
//    mensajes que produjo PostgreSQL y compara el JSON byte a byte con el original.
// 2. Cifra cada caso con las primitivas de openpgp-php en el formato de pgp_sym_encrypt y lo escribe en el TSV
//    de salida para que PostgreSQL lo descifre (paso 3).
//
// Usa la clave fija de la versión PHP (CLAVE_CREDENCIALES): si difiere de la de PostgreSQL, falla con ClaveIncorrecta.

declare(strict_types=1);

$raiz = (string) getenv('PHPAPI_DIR');
if ($argc !== 3 || !is_file($raiz . '/nucleo/Credenciales.php')) {
    fwrite(STDERR, "Uso: PHPAPI_DIR=<phpApi> php prueba-php.php <postgresql.json> <salida.tsv>\n");
    exit(2);
}

define('RAIZ_API', $raiz);
require RAIZ_API . '/nucleo/Credenciales.php';

$clave = CLAVE_CREDENCIALES;
$casos = json_decode((string) file_get_contents($argv[1]), true, 32, JSON_THROW_ON_ERROR);

$correctos = 0;
$salida = '';
foreach ($casos as $caso) {
    $resultado = descifrarCredenciales($caso['cifrado'], $clave);
    if ($resultado['json'] === $caso['credenciales']) {
        $correctos++;
    } else {
        fwrite(STDERR, "  FALLA {$caso['nombre']}: " . ($resultado['motivo'] ?? 'el JSON descifrado no coincide') . "\n");
    }

    $salida .= "php\t{$caso['nombre']}\t" . cifrar($caso['credenciales'], $clave) . "\n";
}

file_put_contents($argv[2], $salida);
echo 'PHP descifra PostgreSQL: ' . $correctos . '/' . count($casos) . "\n";
exit($correctos === count($casos) && $correctos > 0 ? 0 : 1);

/** Mismo formato que fn_encrypt_credentials: AES-256, S2K iterado y con sal (SHA-1), MDC, literal 't'. */
function cifrar(string $json, string $clave): string
{
    cargarOpenPgp();
    $s2k = new OpenPGP_S2K(random_bytes(8), 2, 65536, 3);
    [$cifrador, $bytesClave, $bloque] = OpenPGP_Crypt_Symmetric::getCipher(9);
    $cifrador->setKey($s2k->make_key($clave, $bytesClave));

    $literal = (new OpenPGP_LiteralDataPacket($json, ['format' => 't', 'filename' => '', 'timestamp' => 0]))->to_bytes();
    $prefijo = random_bytes($bloque);
    $claro = $prefijo . substr($prefijo, -2) . $literal . "\xD3\x14";
    $claro .= hash('sha1', $claro, true);
    $relleno = $bloque - (strlen($claro) % $bloque);
    $datos = new OpenPGP_IntegrityProtectedDataPacket(substr($cifrador->encrypt($claro . str_repeat("\0", $relleno)), 0, strlen($claro)));

    $mensaje = new OpenPGP_Message([new OpenPGP_SymmetricSessionKeyPacket($s2k, '', 9, 4), $datos]);
    return base64_encode($mensaje->to_bytes());
}
