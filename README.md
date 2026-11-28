# Foll — NotificationCommunication

Microservicio de notificaciones, tokens push, SMS, enlaces temporales y SignalR. La recepción de eventos es por RabbitMQ, siguiendo los contratos y consumidores de Care. La API de usuarios valida JWT localmente; no solicita tokens de servicio ni consulta a IAM para el nombre de quien cerró una emergencia.

## Entradas y salidas

| Flujo | Implementación |
|---|---|
| API `/api/notifications` y tokens push | JWT local, userId y comprobación de propiedad |
| Hub `/hubs/notifications` | JWT; grupo personal `user:{userId}` |
| Invitaciones de Care | Consume `care.invitation-created.v1`, `care.invitation-accepted.v1`, `care.invitation-rejected.v1` |
| Incidentes de Emergency | Consume apertura/cierre desde su outbox RabbitMQ |
| Alertas de Devices | Consume batería baja/recuperada, desconexión/reconexión |
| Telemetría de Devices | RabbitMQ → buffer efímero → SignalR; descarta datos de más de 30 segundos |
| Destinatarios de las alertas | HTTP a Care `/internal/patients/{id}/notification-recipients` |
| Ubicación de un enlace público | Valida token temporal y consulta Emergency por su ruta interna protegida |
| Entrega final | Push/SMS y SignalR, manteniendo reglas y fallback del monolito |

No hay endpoints HTTP `/internal/notifications/*` de recepción ni una API key general para invocar todo el microservicio. La autenticación de los eventos corresponde a las credenciales/permisos del broker. La llave compartida `InternalApi:BackgroundQueryKey` solo se envía en las consultas HTTP de destinatarios y ubicación, que no tienen sesión de usuario.

## Persistencia y confirmaciones

Colas durables:

- `notificationcommunication.invitation-events.v1`
- `notificationcommunication.emergency-events.v1`
- `notificationcommunication.device-events.v1`

Cada una conserva su propia suscripción. El consumidor valida versión, ID, correlación, routing key y cuerpo antes de aceptar. Para alertas/invitaciones confirma al broker después de persistir una inbox deduplicada; un worker procesa el evento después. La aceptación no equivale a notificación entregada al usuario. La telemetría no se persiste en esa inbox.

La adaptación de invitaciones conserva destinatario y estado del contrato actual de Care. El monolito desactiva por defecto su consumidor de la misma cola mediante `NotificationCommunication:LocalInvitationConsumerEnabled=false`; no deben competir dos hubs por esos mensajes.

`ClosedByName` llega en el evento de Emergency desde el JWT validado de quien hizo la operación. Los eventos antiguos sin ese campo continúan deserializándose con nombre nulo. No se propagan JWT en mensajes ni se consulta IAM desde el worker para ese nombre.

La inbox distingue procesamiento y resultado de entrega. Como en el monolito, fallos capturados de push/SMS se registran como Failed y no crean un sistema adicional de reenvío por destinatario. Se conserva el manejo de errores de cierre SignalR del monolito. El transporte sigue el patrón de reintento/cuarentena de Care; no garantiza entrega exactamente una vez ante efectos externos o varias réplicas.

## Desarrollo

`appsettings.json` contiene configuración local: Care :5245, Emergency :5255, PostgreSQL `foll_notifications`, clave JWT compartida con IAM, llave para consultas de contexto y credenciales RabbitMQ. El puerto del servicio es 5257.

`ApplyMigrationsOnStartup=true` en Development. La base local fue creada con su migración inicial, con cinco tablas del esquema `notification`: notificaciones, SMS, tokens push, enlaces e inbox. Las migraciones están desactivadas por defecto fuera de desarrollo.

Push permanece en Fake. SMS admite Fake, Twilio e Infobip. Sin overrides, appsettings.json mantiene Fake; el archivo local .env selecciona Infobip para las pruebas.

### SMS con Infobip

El backend carga automáticamente `.env` desde el directorio de trabajo antes de crear la configuración. Las variables de entorno existentes tienen prioridad; los argumentos de línea de comandos conservan la prioridad de ASP.NET. Ejecutar desde la raíz de este microservicio. No guardar la API key en el frontend.

Si no existe `.env`, copiar `.env.example` a `.env`. Completar `Sms__ApiKey` y `Sms__BaseUrl` con los datos del portal de Infobip (URL HTTPS base sin `/sms/3/messages`). El remitente `Sms__FromPhoneNumber=InfoSMS` sirve para pruebas; usar el remitente autorizado de la cuenta cuando corresponda. La API key requiere permiso `sms:message:send`. En una cuenta trial, verificar el teléfono destinatario en Infobip.

Iniciar con `dotnet run --launch-profile http`, con Care, Emergency, PostgreSQL y RabbitMQ disponibles. Crear/usar un paciente con un contacto de emergencia que tenga el teléfono verificado y provocar una apertura de incidente de caída mediante el flujo existente de Emergency. Notifications consumirá el evento y enviará el SMS con enlace temporal. Para repetir la prueba usar otro incidente: se conserva la deduplicación por incidente y teléfono, incluso si el intento anterior falló.

No se modificaron las reglas de fallback: los contactos de emergencia reciben SMS por caída; los cuidadores reciben SMS cuando no tienen tokens push o todos sus tokens activos resultan inválidos. Los demás eventos no disparan SMS. `Notifications:PublicBaseUrl` debe ser accesible desde el teléfono para abrir el enlace de ubicación; localhost solo funciona en la máquina de desarrollo.

Se conserva el registro `SmsNotificationLogs`: `Sent` indica aceptación del proveedor y guarda su `messageId`; no confirma entrega al teléfono. Los errores HTTP, rechazos y respuestas inválidas se registran como `Failed`. No se reintentan automáticamente envíos ambiguos por timeout para evitar duplicados, ni se agregaron webhooks de entrega.

Pruebas sin envío real: `dotnet test tests/Foll.NotificationCommunication.Tests.csproj`. La suite del adaptador verifica autenticación, formato del request, aceptación, rechazo, configuración incompleta y fallos HTTP/red con un transporte simulado.

Referencia: https://www.infobip.com/docs/developer-resources/quickstart

### Correo con Brevo

El `.env` local incluye `Email__Provider=Brevo`, `Email__ApiKey=` y `Email__SenderEmail=`. Completar una API key v3 de Brevo (no la clave SMTP) y un remitente registrado/verificado en Brevo. `Email__SenderName=Foll` configura el nombre visible. La URL del proveedor es fija: `https://api.brevo.com/v3/smtp/email`. No requiere paquetes adicionales ni migraciones. Sin configuración, el proveedor por defecto es `Disabled`; para desactivar los correos usar `Email__Provider=Disabled`.

Reiniciar/recompilar IAM, Care y Notifications: la consulta interna protegida IAM → Care → Notifications incluye ahora el email del usuario. Los contratos conservan los campos previos y toleran email ausente. No se agregaron consultas desde Notifications a IAM ni cambios en la autenticación. Un servicio que siga ejecutando la versión anterior puede devolver destinatarios sin correo.

Una nueva caída con `incidentKey` envía correo adicional a los cuidadores devueltos por Care (incluido el principal) que tengan email. Puede ser Gmail u otro proveedor. Los contactos de emergencia sin cuenta siguen usando SMS. El correo contiene el aviso y un enlace temporal de ubicación; no depende del éxito de push ni de SMS. Los demás eventos no envían correo. Se deduplican emails dentro del evento y el registro previo por usuario/incidente impide reintentos automáticos, incluso tras fallo. No se garantiza exactamente una vez ante rollback de transacción o múltiples réplicas, como en los proveedores existentes.

Los resultados se guardan en `notification.notification_logs` con `notification_channel='Email'`, destinatario/incidente en `data_json`, estado, error y `provider_message_id`. Estos registros no aparecen en el listado de notificaciones de la app ni publican un segundo evento SignalR. `Sent` significa aceptación por Brevo, no entrega confirmada en Gmail; revisar los logs transaccionales de Brevo para rebotes/entrega y la carpeta spam del destinatario. Fallos capturados del proveedor se registran sin modificar el resultado previo de SMS/push. Las pruebas usan HTTP simulado; la prueba real requiere completar API key y remitente.

Referencia: https://developers.brevo.com/docs/send-a-transactional-email

```powershell
dotnet tool restore
dotnet ef database update
dotnet run --launch-profile http
```

Levantar RabbitMQ y PostgreSQL para el procesamiento. El frontend utiliza `http://localhost:8000` para la API y `http://localhost:8000/hubs/notifications` para SignalR. Kong dirige esas rutas a este microservicio; :5257 queda como destino interno. `Notifications:PublicBaseUrl` usa el gateway para los enlaces nuevos de ubicación.

## Pruebas

```powershell
dotnet test tests/Foll.NotificationCommunication.Tests.csproj
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/Smoke-Test.ps1 -CheckDatabase
```

La suite ya no referencia proxies que no existen en el monolito; verifica los emisores reales de Emergency/Devices contra el receptor y los contratos de Care. El smoke comprueba JWT, las tablas y el handshake WebSocket SignalR sin procesar alertas. Para aceptación/limpieza en PostgreSQL y transporte real RabbitMQ, usar `dotnet run --project tests/Integration.Checks/Integration.Checks.csproj -- --rabbitmq` desde Emergency; los recursos de la prueba son temporales.

## Alcance conservado

La eliminación de cuenta IAM → Notifications permanece excluida según el alcance previo. No se agregaron eventos de negocio salientes artificiales de Notifications: sus salidas actuales son proveedores y SignalR. No se migraron datos históricos ni se modificaron despliegues/redes.
