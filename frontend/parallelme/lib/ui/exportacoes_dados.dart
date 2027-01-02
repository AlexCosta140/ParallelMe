import 'dart:convert';

import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart' show kIsWeb;
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

part 'visualizacao_exportacoes.dart';
part 'detalhes_exportacao.dart';
part 'detalhes_exportacao_complementares.dart';

const _rota = 'api/privacidade/exportacoes';
const _secoes = {
  'perfil': 'Perfil',
  'aceites-e-consentimentos': 'Aceites e consentimentos',
  'historias': 'Histórias',
  'memorias': 'Memórias',
  'pagamentos': 'Pagamentos',
  'solicitacoes': 'Solicitações LGPD',
  'conversas': 'Conversas com IA',
  'suporte': 'Chamados de suporte',
  'arquivos': 'Informações sobre arquivos',
  'chats': 'Chats',
  'comentarios': 'Comentários',
  'notificacoes': 'Notificações',
  'preferencias-notificacoes': 'Preferências de notificações',
  'preferencias-conta': 'Preferências da conta',
  'onboarding': 'Primeiros passos',
  'sessoes': 'Sessões',
  'identidades-externas': 'Identidades externas',
  'assinatura': 'Assinatura',
  'creditos': 'Créditos',
  'armazenamento': 'Armazenamento',
  'avatares': 'Avatares',
  'missoes': 'Missões',
  'etapas-missoes': 'Etapas de missões',
  'bifurcacoes': 'Bifurcações',
  'alternativas': 'Alternativas',
  'colecoes': 'Coleções',
  'itens-colecoes': 'Itens de coleções',
  'historico-historias': 'Histórico de histórias',
  'historico-memorias': 'Histórico de memórias',
  'historico-bifurcacoes': 'Histórico de bifurcações',
  'historico-alternativas': 'Histórico de alternativas',
  'marcos': 'Marcos',
  'agenda-pessoal': 'Minha Agenda',
  'avisos-vistos-agenda': 'Avisos da agenda vistos',
};
const _paginaUnica = {
  'perfil',
  'preferencias-conta',
  'assinatura',
  'armazenamento',
};
const _status = {
  'DISPONIVEL': 'Disponível',
  'EXPIRADA': 'Expirada',
  'REVOGADA': 'Revogada',
};

class ExportacoesDadosTela extends StatefulWidget {
  const ExportacoesDadosTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<ExportacoesDadosTela> createState() => _ExportacoesDadosTelaState();
}

class _ExportacoesDadosTelaState extends State<ExportacoesDadosTela> {
  int _versao = 0;

  Future<void> _abrir(String? id) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _ExportacaoTela(api: widget.api, id: id),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Exportar meus dados')),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Nenhuma autorização de exportação registrada.',
      cabecalho: [
        const Aviso(
          'Os dados são exportados em JSON, por seção e página, na sessão que autorizou o acesso.',
        ),
        const SizedBox(height: 12),
        Align(
          alignment: Alignment.centerLeft,
          child: FilledButton.icon(
            onPressed: () => _abrir(null),
            icon: const Icon(Icons.lock_open_rounded),
            label: const Text('Autorizar nova exportação'),
          ),
        ),
        const SizedBox(height: 16),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.file_download_outlined),
                title: Text(_status[item['status']] ?? 'Status indisponível'),
                subtitle: Text(
                  'Criada em ${horarioFormatado(context, item['criadaEm'] as String)}',
                ),
                onTap: () => _abrir(item['exportacaoId'] as String),
                trailing: const Icon(Icons.chevron_right_rounded),
              ),
            ),
        ],
      ),
    ),
  );
}

class _ExportacaoTela extends StatefulWidget {
  const _ExportacaoTela({required this.api, this.id});
  final ParallelMeApi api;
  final String? id;

  @override
  State<_ExportacaoTela> createState() => _ExportacaoTelaState();
}

class _ExportacaoTelaState extends State<_ExportacaoTela> {
  late String? _id = widget.id;
  late Future<Dados> _dados = _carregar();
  final _form = GlobalKey<FormState>();
  final _senha = TextEditingController();
  final _pagina = TextEditingController(text: '1');
  String _secao = 'perfil';
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter('$_rota/$_id');

  @override
  void dispose() {
    _senha.dispose();
    _pagina.dispose();
    super.dispose();
  }

  Future<void> _executar(Future<void> Function() acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await acao();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _autorizar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar exportação dos dados',
      item: 'Dados pessoais da conta',
      efeito: 'A confirmação autoriza a emissão do arquivo com seus dados pessoais.',
      confirmar: 'Autorizar exportação',
      icone: Icons.download_outlined,
    );
    if (!confirmou || !mounted || _ocupado) return;
    await _executar(() async {
      try {
        final dados = objeto(
          await widget.api.gravar('POST', _rota, {'senhaAtual': _senha.text}),
        );
        if (!mounted) return;
        _senha.clear();
        setState(() {
          _id = dados['exportacaoId'] as String;
          _dados = Future.value(dados);
        });
      } on ApiFalha catch (erro) {
        if (erro.status == 403) {
          throw const ApiFalha(
            'Não foi possível autorizar a exportação. Confira a senha e a sessão.',
          );
        }
        rethrow;
      }
    });
  }

  Future<void> _baixar() => _executar(() async {
    if (!_form.currentState!.validate()) return;
    final pagina = _paginaUnica.contains(_secao)
        ? 1
        : int.parse(_pagina.text.trim());
    final secao = _secao;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar download de dados pessoais',
      item: 'Exportação da conta',
      efeito: 'Depois de salvar, o arquivo ficará no local escolhido para o download.',
      confirmar: 'Baixar dados',
      icone: Icons.download_outlined,
      dados: [
        ('Seção', _secoes[secao] ?? secao),
        ('Página', pagina.toString()),
      ],
    );
    if (!confirmou || !mounted) return;
    final bytes = await widget.api.baixarExportacao(_id!, secao, pagina);
    if (!mounted) return;
    final nome = 'parallelme-$secao-$pagina';
    final destino = kIsWeb
        ? await FileSaver.instance.saveFile(
            name: nome,
            bytes: bytes,
            fileExtension: 'json',
            mimeType: MimeType.custom,
            customMimeType: 'application/json',
          )
        : await FileSaver.instance.saveAs(
            name: nome,
            bytes: bytes,
            fileExtension: 'json',
            mimeType: MimeType.custom,
            customMimeType: 'application/json',
          );
    if (mounted && destino != null && destino.isNotEmpty) {
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(kIsWeb ? 'Download iniciado.' : 'Arquivo salvo.'),
        ),
      );
    }
  });

  Future<void> _revogar() async {
    final ok = await revisarAcao(
      context,
      titulo: 'Revogar exportação',
      item: 'Exportação selecionada',
      efeito: 'Esta autorização deixará de permitir novos downloads.',
      confirmar: 'Revogar',
      icone: Icons.file_download_off_outlined,
    );
    if (!ok || !mounted) return;
    await _executar(() async {
      await widget.api.excluir('$_rota/$_id');
      if (mounted) setState(() => _dados = _carregar());
    });
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Exportação de dados')),
      body: _id == null
          ? Form(
              key: _form,
              child: ColunaCentral(
                largura: 700,
                children: [
                  const Aviso(
                    'Confirme sua senha para autorizar a exportação. A nova autorização substitui a anterior desta sessão.',
                  ),
                  const SizedBox(height: 14),
                  TextFormField(
                    controller: _senha,
                    obscureText: true,
                    enabled: !_ocupado,
                    autocorrect: false,
                    enableSuggestions: false,
                    maxLength: 1024,
                    decoration: const InputDecoration(
                      labelText: 'Senha atual',
                      counterText: '',
                    ),
                    validator: (valor) => valor == null || valor.isEmpty
                        ? 'Informe sua senha.'
                        : null,
                  ),
                  const SizedBox(height: 14),
                  if (_erro != null) Aviso(_erro!, erro: true),
                  AcaoPrincipal(
                    'Autorizar exportação',
                    ocupado: _ocupado,
                    acao: _autorizar,
                  ),
                ],
              ),
            )
          : Leitura(
              futuro: _dados,
              recarregar: () => setState(() => _dados = _carregar()),
              montar: (dados) {
                final disponivel = dados['status'] == 'DISPONIVEL';
                final baixar = disponivel && dados['nestaSessao'] == true;
                return Form(
                  key: _form,
                  child: ColunaCentral(
                    largura: 760,
                    children: [
                      PainelCosmos(
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            Text(
                              _status[dados['status']] ?? 'Status indisponível',
                              style: Theme.of(context).textTheme.titleLarge,
                            ),
                            Text(
                              'Validade · ${horarioFormatado(context, dados['expiraEm'] as String)}',
                            ),
                          ],
                        ),
                      ),
                      const SizedBox(height: 14),
                      if (_erro != null) Aviso(_erro!, erro: true),
                      if (disponivel && !baixar)
                        const Aviso(
                          'Esta autorização foi criada em outra sessão. Crie uma autorização nesta sessão para baixar os dados.',
                        ),
                      if (baixar) ...[
                        OutlinedButton.icon(
                          onPressed: _ocupado
                              ? null
                              : () => Navigator.of(context).push<void>(
                                  MaterialPageRoute(
                                    builder: (_) => _ExplorarExportacao(
                                      api: widget.api,
                                      id: _id!,
                                    ),
                                  ),
                                ),
                          icon: const Icon(Icons.visibility_outlined),
                          label: const Text('Consultar dados no app'),
                        ),
                        const SizedBox(height: 12),

                        DropdownButtonFormField<String>(
                          initialValue: _secao,
                          isExpanded: true,
                          decoration: const InputDecoration(labelText: 'Seção'),
                          items: [
                            for (final secao in _secoes.entries)
                              DropdownMenuItem(
                                value: secao.key,
                                child: Text(secao.value),
                              ),
                          ],
                          onChanged: _ocupado
                              ? null
                              : (valor) => setState(() {
                                  _secao = valor!;
                                  _pagina.text = '1';
                                }),
                        ),
                        const SizedBox(height: 12),
                        if (!_paginaUnica.contains(_secao))
                          TextFormField(
                            controller: _pagina,
                            enabled: !_ocupado,
                            keyboardType: TextInputType.number,
                            decoration: const InputDecoration(
                              labelText: 'Página',
                            ),
                            validator: (valor) {
                              final numero = int.tryParse(valor?.trim() ?? '');
                              return numero == null ||
                                      numero < 1 ||
                                      numero > 10000
                                  ? 'Informe uma página de 1 a 10.000.'
                                  : null;
                            },
                          ),
                        const SizedBox(height: 12),
                        AcaoPrincipal(
                          'Baixar JSON',
                          ocupado: _ocupado,
                          acao: _baixar,
                        ),
                      ],
                      if (disponivel)
                        TextButton(
                          onPressed: _ocupado ? null : _revogar,
                          child: const Text('Revogar autorização'),
                        ),
                    ],
                  ),
                );
              },
            ),
    ),
  );
}
