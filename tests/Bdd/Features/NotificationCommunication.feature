@bdd @notificationcommunication
Feature: Ocho funcionalidades de NotificationCommunication
  Escenarios aislados sin dependencias de infraestructura externa.

  # GET /api/notifications
  @function_1 @http
  Scenario Outline: Listar notificaciones propias y rechazar acceso anonimo
    Given la funcionalidad "listar-notificaciones" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | usuario autenticado | 200 |
      | solicitud anonima | 401 |

  # GET /api/notifications/{id}
  @function_2 @http
  Scenario Outline: Consultar notificacion propia sin exponer la de otro usuario
    Given la funcionalidad "consultar-notificacion" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | notificacion del usuario autenticado | 200 |
      | notificacion de otro usuario | 404 |

  # GET /api/notifications/{id}/delivery-status
  @function_3 @http
  Scenario Outline: Consultar estado de entrega de notificacion propia
    Given la funcionalidad "estado-entrega" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | estado de notificacion propia | 200 |
      | estado de notificacion ajena | 404 |

  # POST /api/notifications/{id}/read
  @function_4 @http
  Scenario Outline: Marcar notificacion propia como leida
    Given la funcionalidad "marcar-leida" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | notificacion propia pendiente de lectura | 200 |
      | notificacion ajena pendiente de lectura | 400 |

  # POST /api/notifications/{id}/acknowledge
  @function_5 @http
  Scenario Outline: Confirmar atencion de notificacion propia
    Given la funcionalidad "confirmar-atencion" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | notificacion propia pendiente de atencion | 200 |
      | notificacion ajena pendiente de atencion | 400 |

  # POST /api/notifications/push-tokens
  @function_6 @http
  Scenario Outline: Registrar token para usuario del JWT y rechazar token vacio
    Given la funcionalidad "registrar-token" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | token push no vacio | 200 |
      | token push vacio | 400 |

  # GET /api/notifications/push-tokens
  @function_7 @http
  Scenario Outline: Listar tokens propios y rechazar acceso anonimo
    Given la funcionalidad "listar-tokens" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | dueno de tokens autenticado | 200 |
      | consulta anonima de tokens | 401 |

  # DELETE /api/notifications/push-tokens/{id}
  @function_8 @http
  Scenario Outline: Desactivar token propio y preservar token de otro usuario
    Given la funcionalidad "desactivar-token" en el contexto "<contexto>"
    When ejecuto la funcionalidad
    Then el resultado es "<resultado>"
    And se verifica el contrato y las interacciones

    Examples:
      | contexto | resultado |
      | token del usuario autenticado | 200 |
      | token de otro usuario | 400 |

