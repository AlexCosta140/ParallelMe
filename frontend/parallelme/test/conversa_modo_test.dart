import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:parallelme/api/parallelme_api.dart';
import 'package:parallelme/ui/conversa_sala.dart';

class _ApiChat extends ParallelMeApi {
  _ApiChat(this.modo, {this.legada = false});

  String modo;
  final bool legada;
  final envios = <Dados>[];

  @override
  Future<Object?> consultar(String rota) async => {
    'mensagens': <Dados>[],
    'simulacaoHabilitada': modo == 'SIMULACAO_LOCAL' || modo == 'DEMONSTRACAO',
    'demonstracaoPublica': modo == 'DEMONSTRACAO',
    if (!legada) 'modoGeracao': modo,
  };

  @override
  Future<Object?> gravar(
    String metodo,
    String rota,
    Dados dados, {
    Duration? limite,
  }) async {
    envios.add({...dados});
    if (dados['modoGeracao'] != modo) {
      throw const ApiFalha(
        'O modo da conversa mudou.',
        status: 409,
        codigo: 'CONVERSA_MODO_ALTERADO',
      );
    }
    return {'conteudo': 'Resposta de teste'};
  }
}

Future<void> _abrir(WidgetTester tester, _ApiChat api) async {
  addTearDown(api.dispose);
  await tester.pumpWidget(
    MaterialApp(
      home: ConversaSala(
        api: api,
        rota: 'api/vidas/vida/conversas/conversa',
        item: const {'titulo': 'Conversa de teste', 'statusConversa': 1},
        proprietaria: true,
        edita: true,
        vidaNome: 'Realidade de teste',
      ),
    ),
  );
  await tester.pumpAndSettle();
}

Future<void> _enviar(WidgetTester tester, String texto) async {
  await tester.enterText(find.byType(TextField), texto);
  await tester.pump();
  await tester.tap(find.byTooltip('Enviar mensagem'));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('envia texto no modo real e oculta a opção de anexar', (
    tester,
  ) async {
    final api = _ApiChat('REAL');
    await _abrir(tester, api);

    expect(find.text('IA real · OpenAI'), findsOneWidget);
    expect(find.byTooltip('Anexar imagem ou PDF'), findsNothing);
    await _enviar(tester, 'Explorar uma alternativa');

    final pedido = api.envios.single;
    expect(pedido['modoGeracao'], 'REAL');
    expect(pedido['somenteSimulacao'], isFalse);
    expect(pedido['mensagem'], 'Explorar uma alternativa');
    expect(pedido.containsKey('anexoSimulacao'), isFalse);
  });

  testWidgets('preserva o envio simulado com o contrato anterior', (
    tester,
  ) async {
    final api = _ApiChat('DEMONSTRACAO', legada: true);
    await _abrir(tester, api);

    expect(find.text('Modo demonstrativo'), findsOneWidget);
    expect(find.byTooltip('Anexar imagem ou PDF'), findsOneWidget);
    await _enviar(tester, 'Mensagem demonstrativa');

    expect(api.envios.single['modoGeracao'], 'DEMONSTRACAO');
    expect(api.envios.single['somenteSimulacao'], isTrue);
  });

  testWidgets('modo desconhecido mantém o editor indisponível', (tester) async {
    final api = _ApiChat('DESCONHECIDO');
    await _abrir(tester, api);

    expect(find.byType(TextField), findsNothing);
    expect(api.envios, isEmpty);
  });

  testWidgets('troca de modo preserva o rascunho e aguarda novo envio', (
    tester,
  ) async {
    final api = _ApiChat('DEMONSTRACAO');
    await _abrir(tester, api);
    api.modo = 'REAL';

    await _enviar(tester, 'Preservar este rascunho');

    expect(api.envios.single['modoGeracao'], 'DEMONSTRACAO');
    expect(api.envios.single['somenteSimulacao'], isTrue);
    expect(find.text('IA real · OpenAI'), findsOneWidget);
    final editor = tester.widget<TextField>(find.byType(TextField));
    expect(editor.controller?.text, 'Preservar este rascunho');

    await tester.tap(find.byTooltip('Enviar mensagem'));
    await tester.pumpAndSettle();

    expect(api.envios.length, 2);
    expect(api.envios.last['modoGeracao'], 'REAL');
    expect(api.envios.last['somenteSimulacao'], isFalse);
  });

  testWidgets('voz pede revisão antes de enviar no novo modo', (tester) async {
    tester.view.physicalSize = const Size(420, 900);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);
    const voz = MethodChannel('flutter_tts');
    final mensageiro =
        TestDefaultBinaryMessengerBinding.instance.defaultBinaryMessenger;
    mensageiro.setMockMethodCallHandler(voz, (_) async => 1);
    addTearDown(() => mensageiro.setMockMethodCallHandler(voz, null));

    Future<void> abrirVoz() async {
      await tester.tap(find.text('Conversar por voz'));
      await tester.pumpAndSettle();
    }

    Future<void> enviarVoz(String texto) async {
      await tester.enterText(find.byType(TextField), texto);
      await tester.pumpAndSettle();
      await tester.tap(find.text('Enviar texto'));
      await tester.pumpAndSettle();
    }

    final api = _ApiChat('DEMONSTRACAO');
    await _abrir(tester, api);
    await abrirVoz();
    expect(find.text('Modo demonstrativo'), findsOneWidget);
    api.modo = 'REAL';

    await enviarVoz('Primeiro texto por voz');
    expect(api.envios.single['modoGeracao'], 'DEMONSTRACAO');

    await enviarVoz('Tentar novamente nesta tela');
    expect(api.envios, hasLength(1));
    expect(
      find.text(
        'O modo da conversa mudou. Volte ao chat e abra a conversa por voz novamente.',
      ),
      findsOneWidget,
    );

    await tester.pageBack();
    await tester.pumpAndSettle();
    expect(find.text('IA real · OpenAI'), findsOneWidget);
    await abrirVoz();
    expect(find.text('IA real · OpenAI'), findsOneWidget);
    await enviarVoz('Enviar depois de revisar o modo');
    expect(api.envios, hasLength(2));
    expect(api.envios.last['modoGeracao'], 'REAL');
    expect(api.envios.last['somenteSimulacao'], isFalse);
  });
}
