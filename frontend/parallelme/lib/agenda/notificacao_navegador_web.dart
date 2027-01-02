import 'dart:js_interop';
import 'dart:js_interop_unsafe';

import 'package:web/web.dart' as web;

bool get _disponivel => globalContext.has('Notification');

Future<void> pedirAvisoNavegador() async {
  if (!_disponivel || web.Notification.permission != 'default') return;
  await web.Notification.requestPermission().toDart;
}

void avisarNavegador(void Function() abrir) {
  if (!_disponivel || web.Notification.permission != 'granted') return;
  final aviso = web.Notification(
    'Minha Agenda',
    web.NotificationOptions(
      body: 'Você tem um compromisso pendente no ParallelMe.',
      tag: 'parallelme-minha-agenda',
    ),
  );
  aviso.onclick = ((web.Event _) {
    web.window.focus();
    aviso.close();
    abrir();
  }).toJS;
}
