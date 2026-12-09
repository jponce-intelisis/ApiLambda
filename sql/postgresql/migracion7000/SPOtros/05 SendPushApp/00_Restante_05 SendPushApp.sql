-- =============================================
-- Archivo migrado: 00_Restante_05 SendPushApp.sql
-- Origen: SQL Server (CLR/.NET Assemblies + Funciones CLR)
-- Destino: PostgreSQL 16 (PL/pgSQL)
-- =============================================
-- Advertencias detectadas:
--   Este archivo contiene exclusivamente infraestructura CLR/.NET de SQL Server:
--   - Configuraciones de servidor (SET ANSI_NULLS, TRUSTWORTHY, CLR enabled, ALTER AUTHORIZATION)
--   - CREATE ASSEMBLY de dependencias .NET (System.Net.Http, System.Runtime.Serialization, Newtonsoft.Json)
--   - CREATE ASSEMBLY de ensamblados CLR propietarios (CLRSQLAPI, Push, CLRCRMIntelisis, CLRCRM)
--   - DROP FUNCTION / DROP ASSEMBLY de limpieza
--   PostgreSQL NO soporta ensamblados CLR/.NET.
--   Se generan stubs (funciones placeholder) con RAISE EXCEPTION para cada función CLR.
--   La lógica real debe implementarse en la capa de aplicación o mediante extensiones PostgreSQL
--   (pgsql-http, pg_net, plpython3u, etc.).
--
-- Secciones comentadas:
--   Todo el bloque de SET, ALTER AUTHORIZATION, sp_configure, CREATE ASSEMBLY se omite
--   por no tener equivalente en PostgreSQL.
--
-- Observaciones relevantes:
--   Las funciones CLR originales realizan llamadas HTTP/REST a servicios externos
--   (push notifications, AI/chat, CRM, email, Meta/Facebook, Twilio).
--   Se recomienda mover esta lógica a la capa de aplicación.
-- =============================================

-- =============================================
-- Funciones JSON (String2JSON, JSON2XML, XML2JSON, CLRXMLTOJSON, CLRJSONTOXML)
-- Estas funciones CLR de conversión JSON/XML no tienen equivalente directo.
-- PostgreSQL tiene soporte nativo de JSON (json, jsonb) y XML (xml).
-- No se generan stubs ya que PostgreSQL maneja JSON/XML nativamente.
-- =============================================

-- =============================================
-- FUNCIÓN: dbo.intelisisserviceapi
-- Ensamblado original: CLRSQLAPI.CLRSQLAPI.CLRISProcesar
-- Funcionalidad: Llamada HTTP/REST a IntelisisService API
-- =============================================
CREATE OR REPLACE FUNCTION dbo.intelisisserviceapi(
    parurl        text,
    paruser       text,
    parpassword   text,
    parsolicitud  text
)
RETURNS TABLE (id text, ok text, okref text, resultado text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.intelisisserviceapi: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRSQLAPI.CLRSQLAPI.CLRISProcesar. '
        'Mover lógica a capa de aplicación (llamada HTTP/REST).';

    RETURN QUERY SELECT NULL::text, NULL::text, NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.sendpushapp
-- Ensamblado original: Push.CLRPush.SendPushApp
-- Funcionalidad: Envío de notificaciones push
-- =============================================
CREATE OR REPLACE FUNCTION dbo.sendpushapp(
    parapi            text,
    parapp            text,
    paruser           text,
    parpass           text,
    partitulo         text,
    parmensaje        text,
    pardestinatarios  text,
    pardata           text
)
RETURNS TABLE (ok integer, okref text, multicast_id integer, success integer, failure integer, canonical_ids integer, message_id text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.sendpushapp: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.SendPushApp. '
        'Mover lógica a capa de aplicación (push notifications).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::integer, NULL::integer, NULL::integer, NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.getaihistory
-- Ensamblado original: Push.CLRPush.AIHistory
-- Funcionalidad: Obtener historial de conversaciones AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.getaihistory(
    parapi           text,
    paruser          text,
    parpass          text,
    parcategory_id   text
)
RETURNS TABLE (ok integer, okref text, query_id integer, message text, response text, sqlstring text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.getaihistory: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.AIHistory. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::integer, NULL::text, NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.getaicontacts
-- Ensamblado original: Push.CLRPush.AIContacts
-- Funcionalidad: Obtener contactos AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.getaicontacts(
    parapi   text,
    paruser  text,
    parpass  text
)
RETURNS TABLE (ok integer, okref text, category_id integer, category_name text, contact_name_display text, registration_date text, category_status boolean)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.getaicontacts: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.AIContacts. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::integer, NULL::text, NULL::text, NULL::text, NULL::boolean WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.sendchat
-- Ensamblado original: Push.CLRPush.SendChatAI
-- Funcionalidad: Enviar mensaje a chat AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.sendchat(
    parapi            text,
    paruser           text,
    parpass           text,
    parcategory_name  text,
    parmessage        text
)
RETURNS TABLE (ok integer, okref text, suggestions text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.sendchat: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.SendChatAI. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.sqlbuilder
-- Ensamblado original: Push.CLRPush.AISQLBuilder
-- Funcionalidad: Generación de SQL mediante AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.sqlbuilder(
    parapi      text,
    paruser     text,
    parpass     text,
    parmessage  text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.sqlbuilder: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.AISQLBuilder. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.sqlquery
-- Ensamblado original: Push.CLRPush.AISQLQuery
-- Funcionalidad: Consulta SQL mediante AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.sqlquery(
    parapi      text,
    paruser     text,
    parpass     text,
    parmessage  text
)
RETURNS TABLE (ok integer, okref text, data text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.sqlquery: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.AISQLQuery. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.senddocument
-- Ensamblado original: Push.CLRPush.DocumentUploadAI
-- Funcionalidad: Subir documento a servicio AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.senddocument(
    parapi           text,
    paruser          text,
    parpass          text,
    parbot_id        text,
    parcategory_id   text,
    parfile_name     text,
    partitle         text,
    parfile          bytea
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.senddocument: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.DocumentUploadAI. '
        'Mover lógica a capa de aplicación (upload HTTP multipart).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.removedocument
-- Ensamblado original: Push.CLRPush.DocumentDeleteAI
-- Funcionalidad: Eliminar documento de servicio AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.removedocument(
    parapi           text,
    paruser          text,
    parpass          text,
    parbot_id        text,
    parcategory_id   text,
    parfile_name     text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.removedocument: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.DocumentDeleteAI. '
        'Mover lógica a capa de aplicación (llamada HTTP DELETE).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.validatedocument
-- Ensamblado original: Push.CLRPush.ValidateDocumentAI
-- Funcionalidad: Validar documento mediante AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.validatedocument(
    parapi             text,
    paruser            text,
    parpass            text,
    pardocument_type   text,
    parfile            bytea,
    parfull_name       text
)
RETURNS TABLE (ok integer, okref text, status text, analysis text, document_match boolean, name_match boolean, metadata text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.validatedocument: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.ValidateDocumentAI. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::text, NULL::text, NULL::boolean, NULL::boolean, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.aianalysis
-- Ensamblado original: Push.CLRPush.AIAnalysis
-- Funcionalidad: Análisis mediante AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.aianalysis(
    parapi                text,
    paruser               text,
    parpass               text,
    paroriginal_question  text,
    parresponse_data      text,
    paranalysis_prompt    text,
    parprovider           text,
    parbot_category       text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.aianalysis: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.AIAnalysis. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.cvanalysis
-- Ensamblado original: Push.CLRPush.CVAnalysis
-- Funcionalidad: Análisis de CV mediante AI
-- =============================================
CREATE OR REPLACE FUNCTION dbo.cvanalysis(
    parapi           text,
    paruser          text,
    parpass          text,
    parfile          bytea,
    pardescripcion   text
)
RETURNS TABLE (ok integer, okref text, score_general integer, experiencia integer, habilidades_tecnicas integer, match integer, analisis text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.cvanalysis: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: Push.CLRPush.CVAnalysis. '
        'Mover lógica a capa de aplicación (llamada HTTP a servicio AI).';

    RETURN QUERY SELECT NULL::integer, NULL::text, NULL::integer, NULL::integer, NULL::integer, NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.sendcampaing
-- Ensamblado original: CLRCRMIntelisis.[CLR_CRM_Intelisis.CRMCLR].SendCampaing
-- Funcionalidad: Envío de campañas de email marketing
-- =============================================
CREATE OR REPLACE FUNCTION dbo.sendcampaing(
    parsubject        text,
    parfromname       text,
    parreplyto        text,
    paremail          text,
    parfirstname      text,
    parlastname       text,
    parcontenthmtl64  text,
    parhtml           text,
    parattachmenturl  text,
    partype           text,
    paraudienceid     text,
    partipo           text,
    paruri            text,
    parjwtkey         text,
    parid             text,
    parapikey         text,
    paraudiencekey    text,
    parclientid       text,
    parclientsecret   text,
    parredirecturi    text,
    parinternaluser   text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.sendcampaing: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRMIntelisis.[CLR_CRM_Intelisis.CRMCLR].SendCampaing. '
        'Mover lógica a capa de aplicación (integración email marketing).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmmailchimpenviarcorreo
-- Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMMailchimpEnviarCorreo
-- Funcionalidad: Envío de correo vía Mailchimp
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmmailchimpenviarcorreo(
    parsubject   text,
    parfromname  text,
    parreplyto   text,
    paremail     text,
    parname      text,
    parhtml      text,
    parapikey    text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmmailchimpenviarcorreo: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMMailchimpEnviarCorreo. '
        'Mover lógica a capa de aplicación (integración Mailchimp API).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmgmailcorreoenvia
-- Ensamblado original: CLRCRM.[CLR_GMAIL.GmailWorkspace].CorreoEnvia
-- Funcionalidad: Envío de correo vía Gmail Workspace
-- Implementada en «SPOtros/05 SendPushApp/18 CRMGmailCorreoEnvia.sql»
-- (llama a ApiLambda). El stub que estaba aquí se quitó (2026-12-08): si
-- este archivo se ejecutara después, reemplazaría la implementación por el
-- stub, y si se ejecutara antes, el CREATE OR REPLACE de la implementación
-- fallaría porque los nombres de los parámetros son distintos.
-- =============================================

-- =============================================
-- FUNCIÓN: dbo.crmoutlookcorreoenvia
-- Ensamblado original: CLRCRM.[CLR_Outlook.Outlook360Service].SendMail
-- Funcionalidad: Envío de correo vía Microsoft Outlook 365
-- Implementada en «SPOtros/05 SendPushApp/19 CRMOutlookCorreoEnvia.sql»
-- (llama a ApiLambda). El stub que estaba aquí se quitó (2026-12-08): si
-- este archivo se ejecutara después, reemplazaría la implementación por el
-- stub, y si se ejecutara antes, el CREATE OR REPLACE de la implementación
-- fallaría porque los nombres de los parámetros son distintos.
-- =============================================

-- =============================================
-- FUNCIÓN: dbo.crmmetacrearanuncio
-- Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].CreateFullCampaign
-- Funcionalidad: Crear campaña/anuncio en Meta/Facebook
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmmetacrearanuncio(
    paraccesstoken          text,
    parpageid               text,
    paradaccountid          text,
    parformname             text,
    partituloagradecimiento text,
    paragradecimiento       text,
    parbotonagradecimiento  text,
    parprivacyurl           text,
    parquestiontypes        text,
    parurlsite              text,
    parcampaignname         text,
    parstartdate            text,
    parenddate              text,
    paradsetname            text,
    pardailybudget          text,
    paraudience             text,
    parplatforms            text,
    pargenders              text,
    parinterests            text,
    parbehaviors            text,
    parlanguages            text,
    parregions              text,
    parcities               text,
    parminage               integer,
    parmaxage               integer,
    parbidamount            integer,
    paradname               text,
    parmessage              text,
    parfanpage              text,
    parimagedata            bytea,
    parinstagramactorid     text
)
RETURNS TABLE (ok text, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmmetacrearanuncio: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].CreateFullCampaign. '
        'Mover lógica a capa de aplicación (integración Meta/Facebook Ads API).';

    RETURN QUERY SELECT NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmmetaverestatusanuncio
-- Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].GetCampaignStatus
-- Funcionalidad: Ver estatus de campaña en Meta/Facebook
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmmetaverestatusanuncio(
    paraccesstoken   text,
    parpageid        text,
    paradaccountid   text,
    parcampaignid    text
)
RETURNS TABLE (ok text, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmmetaverestatusanuncio: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].GetCampaignStatus. '
        'Mover lógica a capa de aplicación (integración Meta/Facebook Ads API).';

    RETURN QUERY SELECT NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmmetaactualizarestatusanuncio
-- Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].ChangeStatusCampaign
-- Funcionalidad: Actualizar estatus de campaña en Meta/Facebook
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmmetaactualizarestatusanuncio(
    paraccesstoken   text,
    parpageid        text,
    paradaccountid   text,
    parcampaignid    text,
    parestatus       text
)
RETURNS TABLE (ok text, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmmetaactualizarestatusanuncio: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].ChangeStatusCampaign. '
        'Mover lógica a capa de aplicación (integración Meta/Facebook Ads API).';

    RETURN QUERY SELECT NULL::text, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmmetaobtenerprospectos
-- Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].CRMGetLeadsByAdId_KV
-- Funcionalidad: Obtener prospectos/leads de Meta/Facebook
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmmetaobtenerprospectos(
    paraccesstoken   text,
    parpageid        varchar(50),
    paradaccountid   varchar(50),
    paradid          varchar(50)
)
RETURNS TABLE (campid varchar(50), prospectoid varchar(50), fechacreacion text, campo text, valor text, plataforma varchar(50))
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmmetaobtenerprospectos: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_Meta.MetaFacebookService].CRMGetLeadsByAdId_KV. '
        'Mover lógica a capa de aplicación (integración Meta/Facebook Leads API).';

    RETURN QUERY SELECT NULL::varchar(50), NULL::varchar(50), NULL::text, NULL::text, NULL::text, NULL::varchar(50) WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmtwilioenviarwhatsapp
-- Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMTwilioEnviarWhatsapp
-- Funcionalidad: Envío de mensajes WhatsApp vía Twilio
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmtwilioenviarwhatsapp(
    paraccountsid   text,
    parauthtoken    text,
    parfromnumber   text,
    parto           text,
    parmessage      text,
    parmediaurls    text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmtwilioenviarwhatsapp: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMTwilioEnviarWhatsapp. '
        'Mover lógica a capa de aplicación (integración Twilio API).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;

-- =============================================
-- FUNCIÓN: dbo.crmtwilioenviarsms
-- Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMTwilioEnviarSms
-- Funcionalidad: Envío de SMS vía Twilio
-- =============================================
CREATE OR REPLACE FUNCTION dbo.crmtwilioenviarsms(
    paraccountsid   text,
    parauthtoken    text,
    parfromnumber   text,
    parto           text,
    parmessage      text
)
RETURNS TABLE (ok integer, okref text)
LANGUAGE plpgsql
STABLE
AS $body$
BEGIN
    RAISE EXCEPTION 'dbo.crmtwilioenviarsms: Función CLR no implementada en PostgreSQL. '
        'Ensamblado original: CLRCRM.[CLR_CRM_Intelisis.CRMCLR].CRMTwilioEnviarSms. '
        'Mover lógica a capa de aplicación (integración Twilio API).';

    RETURN QUERY SELECT NULL::integer, NULL::text WHERE FALSE;
END;
$body$;
