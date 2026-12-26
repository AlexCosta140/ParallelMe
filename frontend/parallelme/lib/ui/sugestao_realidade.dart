import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'editor_vida.dart';

const _rota = 'api/vidas/sugestoes-ia';

class SugestaoRealidadeTela extends StatefulWidget {
  const SugestaoRealidadeTela({
    super.key,
    required this.api,
    this.cenarioInicial,
  });

  final ParallelMeApi api;
  final String? cenarioInicial;

  @override
  State<SugestaoRealidadeTela> createState() => _SugestaoRealidadeTelaState();
}

class _SugestaoRealidadeTelaState extends State<SugestaoRealidadeTela> {
  final _form = GlobalKey<FormState>();
  late final _cenario = TextEditingController(text: widget.cenarioInicial);
  String? _cenarioEnviado;
  String? _operacao;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _cenario.dispose();
    super.dispose();
  }

  Future<void> _gerar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final cenario = _cenario.text.trim();
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar cenário para simulação',
      item: 'Sugestão de realidade',
      efeito: 'O cenário será enviado ao modo de simulação para preparar uma proposta.',
      confirmar: 'Simular cenário',
      icone: Icons.auto_awesome_outlined,
      dados: [('Cenário informado', cenario)],
    );
    if (!confirmou || !mounted || _ocupado) return;
    if (cenario != _cenarioEnviado || _operacao == null) {
      _cenarioEnviado = cenario;
      _operacao = novoUuid();
    }
    final id = _operacao!;
    setState(() {
      _erro = null;
      _ocupado = true;
    });

    Dados dados;
    try {
      dados = objeto(
        await widget.api.gravar('POST', _rota, {
          'operacaoId': id,
          'cenario': cenario,
          'somenteSimulacao': true,
        }, limite: const Duration(seconds: 75)),
      );
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
      return;
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
    if (!mounted) return;

    final nova = await Navigator.of(context).push<Object>(
      MaterialPageRoute(
        builder: (_) =>
            _RevisaoSugestao(api: widget.api, operacao: id, inicial: dados),
      ),
    );
    if (!mounted) return;
    if (nova == true) _operacao = null;
    if (nova is String) Navigator.pop(context, nova);
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Imaginar uma realidade')),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 680,
          children: [
            Text(
              'E se a sua vida tivesse seguido outro caminho?',
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: 12),
            const Aviso(
              'A proposta é fictícia e só é gerada com a simulação local da API. Ela pode usar créditos de desenvolvimento.',
            ),
            const SizedBox(height: 16),
            TextFormField(
              controller: _cenario,
              enabled: !_ocupado,
              minLines: 3,
              maxLines: 6,
              maxLength: 1200,
              decoration: const InputDecoration(
                labelText: 'Cenário',
                hintText: 'E se eu tivesse aberto uma livraria?',
              ),
              validator: (valor) => (valor?.trim().length ?? 0) < 3
                  ? 'Descreva o cenário com pelo menos 3 caracteres.'
                  : null,
            ),
            if (_erro case final String erro) Aviso(erro, erro: true),
            const SizedBox(height: 12),
            AcaoPrincipal('Simular sugestão', ocupado: _ocupado, acao: _gerar),
          ],
        ),
      ),
    ),
  );
}

class _RevisaoSugestao extends StatefulWidget {
  const _RevisaoSugestao({
    required this.api,
    required this.operacao,
    required this.inicial,
  });

  final ParallelMeApi api;
  final String operacao;
  final Dados inicial;

  @override
  State<_RevisaoSugestao> createState() => _RevisaoSugestaoState();
}

class _RevisaoSugestaoState extends State<_RevisaoSugestao> {
  late Future<Dados> _dados = Future.value(widget.inicial);
  bool _ocupado = false;
  String? _erro;
  String get _caminho => '$_rota/${Uri.encodeComponent(widget.operacao)}';

  void _atualizar() => setState(() {
    _erro = null;
    _dados = widget.api.obter(_caminho);
  });

  Future<void> _descartar() async {
    final confirmou = await revisarAcao(
      context,
      titulo: 'Descartar sugestão',
      item: 'Sugestão de realidade',
      efeito: 'A sugestão deixará de estar disponível para esta operação.',
      confirmar: 'Descartar',
      icone: Icons.auto_awesome_outlined,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.excluir(_caminho);
      if (mounted) Navigator.pop(context, true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _usar(String nome, String descricao) async {
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => EditorVidaTela(
          api: widget.api,
          nomeSugerido: nome,
          descricaoSugerida: descricao,
        ),
      ),
    );
    if (mounted && id != null) Navigator.pop(context, id);
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Revisar sugestão'),
        actions: [
          IconButton(
            onPressed: _ocupado ? null : _atualizar,
            tooltip: 'Atualizar sugestão',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: _atualizar,
        montar: (dados) {
          final nome = dados['nome'];
          final descricao = dados['descricao'];
          final estado = dados['estado'];
          return ColunaCentral(
            largura: 680,
            children: [
              if (estado == 'DISPONIVEL' &&
                  nome is String &&
                  descricao is String) ...[
                const Aviso('Proposta fictícia gerada em simulação.'),
                const SizedBox(height: 12),
                PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        nome,
                        style: Theme.of(context).textTheme.headlineSmall,
                      ),
                      const SizedBox(height: 8),
                      SelectableText(descricao),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                AcaoPrincipal(
                  'Usar no formulário',
                  ocupado: _ocupado,
                  acao: () => _usar(nome, descricao),
                ),
              ] else
                Aviso(
                  estado == 'PROCESSANDO'
                      ? 'A sugestão está em processamento. Use Atualizar sugestão para consultar o resultado.'
                      : 'Esta sugestão está indisponível.',
                ),
              if (_erro case final String erro) Aviso(erro, erro: true),
              if (estado == 'DISPONIVEL' || estado == 'PROCESSANDO')
                TextButton(
                  onPressed: _ocupado ? null : _descartar,
                  child: const Text('Descartar sugestão'),
                ),
            ],
          );
        },
      ),
    ),
  );
}

class PrimeiraRealidadeTela extends StatelessWidget {
  const PrimeiraRealidadeTela({super.key, required this.api});

  final ParallelMeApi api;

  Future<void> _abrir(BuildContext context, Widget editor) async {
    final id = await Navigator.of(context)
        .push<String>(MaterialPageRoute(builder: (_) => editor));
    if (id != null && context.mounted) Navigator.of(context).pop(id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Criar primeira realidade')),
    body: ColunaCentral(
      largura: 720,
      children: [
        Text(
          'Que vida você quer explorar?',
          style: Theme.of(context).textTheme.headlineMedium,
        ),
        const SizedBox(height: 12),
        const Text(
          'Uma realidade é o espaço onde você guarda histórias, registra '
          'memórias e conversa com seu Eu Paralelo.',
        ),
        const SizedBox(height: 24),
        Card(
          child: ListTile(
            leading: const Icon(Icons.explore_outlined, color: violeta),
            title: const Text('Começar com um guia'),
            subtitle: const Text(
              'Responda a perguntas opcionais e revise o cenário antes de simulá-lo.',
            ),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, GuiaPrimeiraRealidade(api: api)),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            leading: const Icon(Icons.edit_outlined, color: ciano),
            title: const Text('Criar manualmente'),
            subtitle: const Text(
              'Dê um nome à realidade e descreva seu ponto de partida.',
            ),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, EditorVidaTela(api: api)),
          ),
        ),
      ],
    ),
  );
}

class GuiaPrimeiraRealidade extends StatefulWidget {
  const GuiaPrimeiraRealidade({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<GuiaPrimeiraRealidade> createState() => _GuiaPrimeiraRealidadeState();
}

class _GuiaPrimeiraRealidadeState extends State<GuiaPrimeiraRealidade> {
  static const _perguntas = [
    'Como você descreveria seu momento atual?',
    'Qual sonho você deixou para depois?',
    'Que hábito você gostaria de mudar?',
  ];
  static const _rotulos = ['Momento atual', 'Sonho adiado', 'Hábito'];
  final _respostas = List.generate(
    _perguntas.length,
    (_) => TextEditingController(),
  );
  int _passo = 0;

  @override
  void dispose() {
    for (final resposta in _respostas) {
      resposta.dispose();
    }
    super.dispose();
  }

  Future<void> _continuar({bool manual = false}) async {
    final respostas = [
      for (var i = 0; i < _respostas.length; i++)
        if (_respostas[i].text.trim().isNotEmpty)
          (_rotulos[i], _respostas[i].text.trim()),
    ];
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => manual
            ? EditorVidaTela(api: widget.api)
            : respostas.isEmpty
            ? SugestaoRealidadeTela(api: widget.api)
            : _PontoDePartidaTela(api: widget.api, respostas: respostas),
      ),
    );
    if (mounted && id != null) Navigator.pop(context, id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Sua primeira realidade')),
    body: ColunaCentral(
      largura: 680,
      children: [
        Text(
          'Explore um caminho que você poderia ter seguido.',
          style: Theme.of(context).textTheme.headlineSmall,
        ),
        const SizedBox(height: 12),
        const Aviso(
          'As respostas são opcionais. No final, você escolhe o que aproveitar na sua realidade.',
        ),
        const SizedBox(height: 16),
        LinearProgressIndicator(
          value: (_passo + 1) / _perguntas.length,
          semanticsLabel: 'Pergunta ${_passo + 1} de ${_perguntas.length}',
        ),
        const SizedBox(height: 16),
        TextField(
          key: ValueKey(_passo),
          controller: _respostas[_passo],
          decoration: InputDecoration(labelText: _perguntas[_passo]),
          minLines: 3,
          maxLines: 5,
          maxLength: 300,
        ),
        Wrap(
          spacing: 12,
          runSpacing: 8,
          children: [
            if (_passo > 0)
              OutlinedButton(
                onPressed: () => setState(() => _passo--),
                child: const Text('Pergunta anterior'),
              ),
            FilledButton(
              onPressed: _passo < _perguntas.length - 1
                  ? () => setState(() => _passo++)
                  : () => _continuar(),
              child: Text(
                _passo < _perguntas.length - 1
                    ? 'Próxima pergunta'
                    : 'Revisar respostas',
              ),
            ),
            TextButton(
              onPressed: () => _continuar(manual: true),
              child: const Text('Criar manualmente'),
            ),
          ],
        ),
      ],
    ),
  );
}

class _PontoDePartidaTela extends StatefulWidget {
  const _PontoDePartidaTela({required this.api, required this.respostas});

  final ParallelMeApi api;
  final List<(String, String)> respostas;

  @override
  State<_PontoDePartidaTela> createState() => _PontoDePartidaTelaState();
}

class _PontoDePartidaTelaState extends State<_PontoDePartidaTela> {
  late final _selecionadas = List.filled(widget.respostas.length, true);

  Future<void> _avancar({required bool simular}) async {
    final contexto = [
      for (final (i, (rotulo, resposta)) in widget.respostas.indexed)
        if (_selecionadas[i]) '$rotulo: $resposta',
    ].join('\n\n');
    final id = await Navigator.of(context).push<String>(
      MaterialPageRoute(
        builder: (_) => simular
            ? SugestaoRealidadeTela(api: widget.api, cenarioInicial: contexto)
            : EditorVidaTela(api: widget.api, descricaoSugerida: contexto),
      ),
    );
    if (mounted && id != null) Navigator.of(context).pop(id);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Seu ponto de partida')),
    body: ColunaCentral(
      largura: 720,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              const Icon(Icons.explore_outlined, color: ciano, size: 36),
              const SizedBox(height: 14),
              Text(
                'Que parte da sua história vem com você?',
                style: Theme.of(context).textTheme.headlineMedium,
              ),
              const SizedBox(height: 10),
              const Text(
                'Escolha as respostas que quer aproveitar. Você pode editar '
                'o texto na próxima etapa antes de salvar ou simular.',
              ),
            ],
          ),
        ),
        const SizedBox(height: 12),
        for (final (i, (rotulo, resposta)) in widget.respostas.indexed)
          Card(
            child: CheckboxListTile(
              title: Text(rotulo),
              subtitle: Text(resposta),
              value: _selecionadas[i],
              onChanged: (valor) =>
                  setState(() => _selecionadas[i] = valor ?? false),
            ),
          ),
        const SizedBox(height: 12),
        Wrap(
          spacing: 12,
          runSpacing: 8,
          children: [
            FilledButton.icon(
              onPressed: () => _avancar(simular: false),
              icon: const Icon(Icons.edit_outlined),
              label: const Text('Continuar no editor'),
            ),
            OutlinedButton.icon(
              onPressed: _selecionadas.contains(true)
                  ? () => _avancar(simular: true)
                  : null,
              icon: const Icon(Icons.auto_awesome_outlined),
              label: const Text('Preparar simulação'),
            ),
          ],
        ),
      ],
    ),
  );
}
