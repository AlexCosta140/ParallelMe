import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'exclusoes_realidades.dart';
import 'decisoes_ui.dart';
import 'funcionalidades_usuario.dart';
import 'exportacoes_dados.dart';
import 'encerramento_conta.dart';

part 'acoes_titular.dart';

const _rota = 'api/privacidade/solicitacoes';
const _tipos = {
  'CONFIRMACAO': 'Confirmação de tratamento',
  'ACESSO': 'Acesso aos dados',
  'CORRECAO': 'Correção de dados',
  'ANONIMIZACAO': 'Anonimização',
  'ELIMINACAO': 'Eliminação de dados',
  'PORTABILIDADE': 'Portabilidade',
  'INFORMACAO_COMPARTILHAMENTO': 'Informação sobre compartilhamento',
  'REVOGACAO_CONSENTIMENTO': 'Revogação de consentimento',
  'REVISAO_DECISAO': 'Revisão de decisão',
  'OUTRA': 'Outra solicitação',
};
const _estados = {
  'RECEBIDA': 'Recebida',
  'EM_ANALISE': 'Em análise',
  'AGUARDANDO_TITULAR': 'Aguardando sua resposta',
  'DEFERIDA': 'Deferida',
  'PARCIALMENTE_DEFERIDA': 'Parcialmente deferida',
  'INDEFERIDA': 'Indeferida',
  'CONCLUIDA': 'Concluída',
  'CANCELADA': 'Cancelada',
};

class PrivacidadeTela extends StatefulWidget {
  const PrivacidadeTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<PrivacidadeTela> createState() => _PrivacidadeTelaState();
}

class _PrivacidadeTelaState extends State<PrivacidadeTela> {
  int _versao = 0;

  Future<void> _abrir(Dados? item) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _SolicitacaoTela(
          api: widget.api,
          id: item?['solicitacaoPrivacidadeId'] as String?,
        ),
      ),
    );
    if (mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Privacidade e LGPD')),
    body: ListaPaginada(
      api: widget.api,
      rota: _rota,
      versao: _versao,
      vazia: 'Você ainda não tem solicitações.',
      cabecalho: [
        Wrap(
          spacing: 12,
          runSpacing: 8,
          children: [
            FilledButton(
              onPressed: () => _abrir(null),
              child: const Text('Nova solicitação'),
            ),
            OutlinedButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _ConsentimentosTela(api: widget.api),
                ),
              ),
              child: const Text('Consentimentos'),
            ),
            OutlinedButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => ExportacoesDadosTela(api: widget.api),
                ),
              ),
              child: const Text('Exportar meus dados'),
            ),

            AcessoAceitesUsuario(api: widget.api),
            TextButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => EncerramentoContaTela(api: widget.api),
                ),
              ),
              child: const Text('Encerramento de conta'),
            ),
            TextButton(
              onPressed: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => ComprovantesExclusaoTela(api: widget.api),
                ),
              ),
              child: const Text('Comprovantes de realidades'),
            ),
          ],
        ),
        const SizedBox(height: 16),
      ],
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(_tipos[item['tipoSolicitacao']] ?? 'Solicitação'),
                subtitle: Text(
                  '${item['protocolo']} · ${_estados[item['statusSolicitacao']] ?? 'Status indisponível'}',
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item),
              ),
            ),
        ],
      ),
    ),
  );
}

class _SolicitacaoTela extends StatefulWidget {
  const _SolicitacaoTela({required this.api, this.id});
  final ParallelMeApi api;
  final String? id;

  @override
  State<_SolicitacaoTela> createState() => _SolicitacaoTelaState();
}

class _SolicitacaoTelaState extends State<_SolicitacaoTela> {
  late String? _id = widget.id;
  late Future<Dados> _dados = _carregar();
  final _form = GlobalKey<FormState>();
  final _texto = TextEditingController();
  final _escopo = TextEditingController();
  String? _tipo;
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter('$_rota/$_id');

  @override
  void dispose() {
    _texto.dispose();
    _escopo.dispose();
    super.dispose();
  }

  Future<void> _gravar(String caminho, Dados dados) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final retorno = await widget.api.gravar('POST', caminho, dados);
      if (!mounted) return;
      setState(() {
        if (_id == null)
          _id = objeto(retorno)['solicitacaoPrivacidadeId'] as String;
        _texto.clear();
        _dados = _carregar();
      });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: Text(_id == null ? 'Nova solicitação LGPD' : 'Solicitação LGPD'),
      ),
      body: _id == null
          ? Form(
              key: _form,
              child: ColunaCentral(
                largura: 700,
                children: [
                  DropdownButtonFormField<String>(
                    initialValue: _tipo,
                    isExpanded: true,
                    decoration: const InputDecoration(
                      labelText: 'Direito solicitado',
                    ),
                    items: [
                      for (final tipo in _tipos.entries)
                        DropdownMenuItem(
                          value: tipo.key,
                          child: Text(tipo.value),
                        ),
                    ],
                    onChanged: _ocupado
                        ? null
                        : (valor) => setState(() => _tipo = valor),
                    validator: (valor) =>
                        valor == null ? 'Escolha um direito.' : null,
                  ),
                  const SizedBox(height: 12),
                  _campo(_texto, 'Descrição (opcional)', 2000),
                  const SizedBox(height: 8),
                  _campo(_escopo, 'Dados envolvidos (opcional)', 1000),
                  if (_erro != null) Aviso(_erro!, erro: true),
                  const SizedBox(height: 14),
                  AcaoPrincipal(
                    'Enviar solicitação',
                    ocupado: _ocupado,
                    acao: () async {
                      if (_ocupado || !_form.currentState!.validate()) return;
                      final tipo = _tipo;
                      final descricao = _texto.text.trim();
                      final escopo = _escopo.text.trim();
                      final confirmou = await revisarAcao(
                        context,
                        titulo: 'Revisar solicitação de privacidade',
                        item: _tipos[tipo] ?? 'Direito selecionado',
                        efeito: 'O pedido seguirá para atendimento com os dados apresentados.',
                        confirmar: 'Enviar solicitação',
                        icone: Icons.privacy_tip_outlined,
                        dados: [
                          if (descricao.isNotEmpty) ('Descrição', descricao),
                          if (escopo.isNotEmpty) ('Dados envolvidos', escopo),
                        ],
                      );
                      if (!confirmou || !mounted || _ocupado) return;
                      await _gravar(_rota, {
                        'tipo': tipo,
                        'descricao': descricao,
                        'escopo': escopo,
                      });
                    },
                  ),
                ],
              ),
            )
          : Leitura(
              futuro: _dados,
              recarregar: () => setState(() => _dados = _carregar()),
              montar: (item) => _detalhe(item),
            ),
    ),
  );

  Widget _campo(TextEditingController controlador, String rotulo, int limite) =>
      TextFormField(
        controller: controlador,
        enabled: !_ocupado,
        maxLength: limite,
        minLines: 2,
        maxLines: 6,
        decoration: InputDecoration(labelText: rotulo),
      );

  Future<void> _abrirAcao(Widget tela) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(builder: (_) => tela),
    );
    if (mudou == true && mounted) setState(() => _dados = _carregar());
  }

  Widget _detalhe(Dados item) {
    final estado = item['statusSolicitacao'];
    final evento = item['eventoComplementoId'];
    final pergunta = item['perguntaComplemento'];
    return ColunaCentral(
      largura: 760,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                _tipos[item['tipoSolicitacao']] ?? 'Solicitação',
                style: Theme.of(context).textTheme.titleLarge,
              ),
              Text('Protocolo ${item['protocolo']}'),
              Text(_estados[estado] ?? 'Status indisponível'),
              Text(
                'Recebida em ${horarioFormatado(context, item['dataRecebimento'] as String)}',
              ),
              for (final campo in {
                'descricaoSolicitacao': 'Descrição',
                'escopoSolicitacao': 'Dados envolvidos',
              }.entries)
                if (item[campo.key] case final String texto
                    when texto.trim().isNotEmpty) ...[
                  const SizedBox(height: 14),
                  Text(campo.value, style: Theme.of(context).textTheme.titleMedium),
                  SelectableText(texto),
                ],
              if (_temParecer(item)) ...[
                const SizedBox(height: 12),
                OutlinedButton.icon(
                  onPressed: () => Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _RespostaTitularTela(item: item),
                    ),
                  ),
                  icon: const Icon(Icons.description_outlined),
                  label: const Text('Ler resposta da equipe'),
                ),
              ],
            ],
          ),
        ),
        const SizedBox(height: 14),
        if (_erro != null) Aviso(_erro!, erro: true),
        if (estado == 'AGUARDANDO_TITULAR' &&
            evento is int &&
            pergunta is String)
          FilledButton.tonal(
            onPressed: () => _abrirAcao(
              _ComplementoTitularTela(api: widget.api, item: item, evento: evento, pergunta: pergunta),
            ),
            child: const Text('Responder pedido de complemento'),
          ),
        if (estado == 'RECEBIDA' || estado == 'AGUARDANDO_TITULAR')
          TextButton(
            onPressed: () => _abrirAcao(
              _CancelarPedidoTitularTela(api: widget.api, item: item),
            ),
            child: const Text('Cancelar solicitação'),
          ),
      ],
    );
  }
}

class _ConsentimentosTela extends StatefulWidget {
  const _ConsentimentosTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_ConsentimentosTela> createState() => _ConsentimentosTelaState();
}

class _ConsentimentosTelaState extends State<_ConsentimentosTela> {
  int _versao = 0;

  Future<void> _abrir(Dados item) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _DetalheConsentimentoTela(api: widget.api, item: item),
      ),
    );
    if (mudou == true && mounted) setState(() => _versao++);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Consentimentos')),
    body: ListaPaginada(
      api: widget.api,
      rota: 'api/privacidade/consentimentos',
      versao: _versao,
      vazia: 'Nenhum consentimento registrado.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(item['nome'] as String),
                subtitle: Text(_situacaoConsentimento(item)),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(item),
              ),
            ),
        ],
      ),
    ),
  );
}
