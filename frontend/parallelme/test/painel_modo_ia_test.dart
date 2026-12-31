import 'package:flutter/material.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:parallelme/api/parallelme_api.dart';
import 'package:parallelme/ui/administracao.dart';

class _ApiAdmin extends ParallelMeApi {
  _ApiAdmin(this.permitido);

  final bool permitido;
  final alteracoes = <Dados>[];
  String modo = 'DEMONSTRACAO';

  @override
  Future<Object?> consultar(String rota) async {
    switch (Uri.parse(rota).path) {
      case 'api/admin/me/permissoes':
        return [
          {
            'codigo': permitido
                ? 'IA.GERIR_MODO_CONVERSA'
                : 'IA.CONSULTAR_CONFIGURACOES',
          },
        ];
      case 'api/admin/ia/modo-conversa':
        return {
          'chave': 'IA.CONVERSAS.MODO',
          'modo': modo,
          'modoEfetivo': modo,
          'origem': 'PAINEL',
          'chaveOpenAiConfigurada': true,
          'emProducao': true,
          'configuracaoInstalada': true,
          'disponivelParaAlterar': true,
          'versaoRegistro': 'AAAAAAAAAAA=',
        };
      case 'api/admin/ia/modo-conversa/historico':
        return [
          {
            'auditoriaId': 1,
            'operador': 'Operadora de teste',
            'modoAnterior': 'DEMONSTRACAO',
            'modoNovo': 'REAL',
            'motivo': 'Teste da troca de modo',
          },
        ];
      default:
        fail('Consulta inesperada: $rota');
    }
  }

  @override
  Future<Object?> gravar(
    String metodo,
    String rota,
    Dados dados, {
    Duration? limite,
  }) async {
    expect(metodo, 'PUT');
    expect(rota, 'api/admin/ia/modo-conversa');
    alteracoes.add({...dados});
    modo = dados['modo'] as String;
    return null;
  }
}

Future<void> _abrirPainel(WidgetTester tester, _ApiAdmin api) async {
  addTearDown(api.dispose);
  await tester.pumpWidget(
    MaterialApp(
      home: Scaffold(body: AcessoPainelAdministrativo(api: api)),
    ),
  );
  await tester.pumpAndSettle();
  await tester.tap(find.text('Painel administrativo'));
  await tester.pumpAndSettle();
}

void main() {
  testWidgets('consulta de modelos não dá acesso à troca de modo', (
    tester,
  ) async {
    final api = _ApiAdmin(false);
    await _abrirPainel(tester, api);
    expect(find.text('Modo da IA das conversas'), findsNothing);
  });

  testWidgets('revisa o modo com a versão e consulta a auditoria', (
    tester,
  ) async {
    final api = _ApiAdmin(true);
    await _abrirPainel(tester, api);
    await tester.tap(find.text('Modo da IA das conversas'));
    await tester.pumpAndSettle();
    expect(find.text('Modo em uso · Demonstração'), findsOneWidget);
    await tester.tap(find.text('Alterar modo da IA'));
    await tester.pumpAndSettle();
    await tester.tap(find.byType(DropdownButtonFormField<String>));
    await tester.pumpAndSettle();
    await tester.tap(find.text('IA real').last);
    await tester.pumpAndSettle();
    await tester.enterText(
      find.byType(TextFormField),
      'Teste da troca de modo',
    );
    await tester.tap(find.text('Confirmar alteração'));
    await tester.pumpAndSettle();
    expect(api.alteracoes, isEmpty);
    await tester.tap(find.widgetWithText(FilledButton, 'Alterar modo da IA'));
    await tester.pumpAndSettle();
    expect(api.alteracoes.single, {
      'modo': 'REAL',
      'motivo': 'Teste da troca de modo',
      'versaoRegistro': 'AAAAAAAAAAA=',
    });
    expect(find.text('Modo em uso · IA real'), findsOneWidget);

    await tester.tap(find.text('Histórico de alterações do modo'));
    await tester.pumpAndSettle();
    expect(find.text('Alterado por · Operadora de teste'), findsOneWidget);
  });
}
