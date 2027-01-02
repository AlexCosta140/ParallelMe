import 'package:flutter/foundation.dart';
import 'package:flutter_local_notifications/flutter_local_notifications.dart';
import 'package:timezone/timezone.dart' as tz;

import 'agenda_modelo.dart';
import 'notificacao_navegador.dart';

class AgendaNotificacoes {
  AgendaNotificacoes({required this.abrir, required this.avisarNoApp});

  final void Function() abrir;
  final void Function() avisarNoApp;
  final _plugin = FlutterLocalNotificationsPlugin();
  Future<void>? _inicializacao;
  bool _exato = false;

  static const _inicioIds = 410000;
  static const _fimIds = _inicioIds + 60;
  static const _detalhes = NotificationDetails(
    android: AndroidNotificationDetails(
      'parallelme_agenda_pessoal',
      'Minha Agenda',
      channelDescription: 'Avisos locais da sua agenda pessoal.',
      importance: Importance.high,
      visibility: NotificationVisibility.private,
    ),
    iOS: DarwinNotificationDetails(presentBadge: false),
  );

  bool get nativo =>
      !kIsWeb &&
      (defaultTargetPlatform == TargetPlatform.android ||
          defaultTargetPlatform == TargetPlatform.iOS);

  AndroidFlutterLocalNotificationsPlugin? get _android => _plugin
      .resolvePlatformSpecificImplementation<
        AndroidFlutterLocalNotificationsPlugin
      >();

  IOSFlutterLocalNotificationsPlugin? get _ios => _plugin
      .resolvePlatformSpecificImplementation<
        IOSFlutterLocalNotificationsPlugin
      >();

  Future<void> iniciar() async {
    if (!nativo) return;
    try {
      await (_inicializacao ??= _iniciarNativo());
    } catch (_) {
      _inicializacao = null;
      rethrow;
    }
  }

  Future<void> _iniciarNativo() async {
    await _plugin.initialize(
      settings: const InitializationSettings(
        android: AndroidInitializationSettings('ic_agenda_notificacao'),
        iOS: DarwinInitializationSettings(
          requestAlertPermission: false,
          requestSoundPermission: false,
          requestBadgePermission: false,
          defaultPresentBadge: false,
        ),
      ),
      onDidReceiveNotificationResponse: (resposta) {
        if (_daAgenda(resposta.id)) abrir();
      },
    );
    final inicio = await _plugin.getNotificationAppLaunchDetails();
    if (inicio?.didNotificationLaunchApp == true &&
        _daAgenda(inicio?.notificationResponse?.id)) {
      abrir();
    }
  }

  Future<bool> autorizar() async {
    if (!nativo) {
      if (kIsWeb) {
        try {
          await pedirAvisoNavegador();
        } catch (_) {
          // Alguns navegadores permitem apenas o aviso enquanto o app está aberto.
        }
      }
      return true;
    }
    await iniciar();
    if (defaultTargetPlatform == TargetPlatform.android) {
      return await _android?.requestNotificationsPermission() ?? false;
    }
    return await _ios?.requestPermissions(alert: true, sound: true) ?? false;
  }

  Future<bool> permitirHorarioExato() async {
    await iniciar();
    return await _android?.requestExactAlarmsPermission() ?? false;
  }

  bool get horarioExato => _exato;

  Future<bool> atualizar(
    List<DateTime> instantes, {
    required bool Function(DateTime) manterRecente,
  }) async {
    if (!nativo) return true;
    await iniciar();
    final permitido = defaultTargetPlatform == TargetPlatform.android
        ? await _android?.areNotificationsEnabled() ?? false
        : (await _ios?.checkPermissions())?.isEnabled ?? false;
    final exato = await _android?.canScheduleExactNotifications() ?? false;
    final desejados = {
      if (permitido)
        for (final instante in instantes)
          'agenda:${instante.millisecondsSinceEpoch}:$exato': instante,
    };
    final existentes = (await _plugin.pendingNotificationRequests()).where(
      (aviso) => _daAgenda(aviso.id),
    );
    final usados = <int>{};
    final agora = DateTime.now();
    for (final aviso in existentes) {
      final solicitado = desejados.remove(aviso.payload) != null;
      if (solicitado ||
          (permitido &&
              _aguardandoEntrega(aviso.payload, agora, manterRecente))) {
        usados.add(aviso.id);
      } else {
        await _plugin.cancel(id: aviso.id);
      }
    }
    var id = _inicioIds;
    for (final aviso in desejados.entries) {
      if (!aviso.value.isAfter(agora)) continue;
      while (usados.contains(id)) {
        id++;
      }
      if (id >= _fimIds) break;
      await _plugin.zonedSchedule(
        id: id++,
        scheduledDate: tz.TZDateTime.from(aviso.value, localAgenda('UTC')),
        notificationDetails: _detalhes,
        androidScheduleMode: exato
            ? AndroidScheduleMode.exactAllowWhileIdle
            : AndroidScheduleMode.inexactAllowWhileIdle,
        title: 'Minha Agenda',
        body: 'Você tem um compromisso pendente no ParallelMe.',
        payload: aviso.key,
      );
    }
    _exato = exato;
    return permitido;
  }

  bool _aguardandoEntrega(
    String? payload,
    DateTime agora,
    bool Function(DateTime) manterRecente,
  ) {
    final partes = payload?.split(':');
    if (partes == null || partes.length != 3) return false;
    final millis = int.tryParse(partes[1]);
    if (millis == null) return false;
    final instante = DateTime.fromMillisecondsSinceEpoch(millis);
    final atraso = agora.difference(instante);
    return !atraso.isNegative &&
        atraso < intervaloAgenda &&
        manterRecente(instante);
  }

  void tocarNoApp() {
    if (nativo) return;
    if (kIsWeb) {
      try {
        avisarNavegador(abrir);
      } catch (_) {
        // O aviso no app também funciona em navegadores sem suporte ao sistema.
      }
    }
    avisarNoApp();
  }

  Future<void> cancelar() async {
    if (!nativo) return;
    await iniciar();
    for (final aviso in await _plugin.pendingNotificationRequests()) {
      if (_daAgenda(aviso.id)) await _plugin.cancel(id: aviso.id);
    }
    for (final aviso in await _plugin.getActiveNotifications()) {
      final id = aviso.id;
      if (id != null && _daAgenda(id)) await _plugin.cancel(id: id);
    }
  }

  bool _daAgenda(int? id) => id != null && id >= _inicioIds && id < _fimIds;
}
