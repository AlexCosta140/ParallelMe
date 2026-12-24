part of 'conversa_sala.dart';

enum _FormatoEnvio {
  copia(
    2,
    'Cópia da conversa',
    'Compartilha as mensagens existentes no momento do envio.',
  ),
  continuo(
    1,
    'Acesso contínuo',
    'Permite acompanhar as mensagens da conversa, incluindo as futuras.',
  );

  const _FormatoEnvio(this.codigo, this.titulo, this.descricao);
  final int codigo;
  final String titulo;
  final String descricao;
}

class _PrepararCompartilhamentoTela extends StatefulWidget {
  const _PrepararCompartilhamentoTela({
    required this.api,
    required this.rota,
    required this.rotaParticipantes,
    required this.titulo,
  });

  final ParallelMeApi api;
  final String rota;
  final String rotaParticipantes;
  final String titulo;

  @override
  State<_PrepararCompartilhamentoTela> createState() =>
      _PrepararCompartilhamentoTelaState();
}

class _PrepararCompartilhamentoTelaState
    extends State<_PrepararCompartilhamentoTela> {
  late Future<Dados> _dados = widget.api.obter(widget.rotaParticipantes);
  final _selecionados = <String>{};
  var _formato = _FormatoEnvio.copia;
  var _todos = false;

  Future<void> _revisar(List<Dados> pessoas) async {
    final destinatarios = pessoas
        .where((pessoa) => _selecionados.contains(pessoa['usuarioId']))
        .toList();
    if (pessoas.isEmpty || (!_todos && destinatarios.isEmpty)) return;
    final enviou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _RevisarEnvioConversaTela(
          api: widget.api,
          rota: widget.rota,
          titulo: widget.titulo,
          formato: _formato,
          todos: _todos,
          destinatarios: destinatarios,
        ),
      ),
    );
    if (enviou == true && mounted) Navigator.of(context).pop(true);
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Compartilhar conversa')),
    body: Leitura(
      futuro: _dados,
      recarregar: () =>
          setState(() => _dados = widget.api.obter(widget.rotaParticipantes)),
      montar: (dados) {
        final pessoas = lista(dados['participantes'])
            .where((pessoa) => pessoa['ehUsuarioAtual'] == false)
            .toList();
        final temSelecao = pessoas.any(
          (pessoa) => _selecionados.contains(pessoa['usuarioId']),
        );
        return ColunaCentral(
          largura: 720,
          children: [
            Text(
              widget.titulo,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            const SizedBox(height: 12),
            DropdownButtonFormField<_FormatoEnvio>(
              initialValue: _formato,
              decoration: const InputDecoration(
                labelText: 'Formato do compartilhamento',
              ),
              items: [
                for (final formato in _FormatoEnvio.values)
                  DropdownMenuItem(value: formato, child: Text(formato.titulo)),
              ],
              onChanged: (formato) {
                if (formato != null) setState(() => _formato = formato);
              },
            ),
            const SizedBox(height: 8),
            Text(_formato.descricao),
            const SizedBox(height: 10),
            if (pessoas.isEmpty)
              const Aviso(
                'Convide alguém para a realidade antes de compartilhar esta conversa.',
              )
            else ...[
              SwitchListTile(
                title: const Text('Todos os participantes da realidade'),
                value: _todos,
                onChanged: (valor) => setState(() => _todos = valor),
              ),
              if (!_todos) ...[
                const Text('Selecione até 50 pessoas.'),
                for (final pessoa in pessoas)
                  CheckboxListTile(
                    title: Text(pessoa['nomeExibicao'] as String),
                    value: _selecionados.contains(pessoa['usuarioId']),
                    onChanged:
                        _selecionados.length >= 50 &&
                            !_selecionados.contains(pessoa['usuarioId'])
                        ? null
                        : (marcado) => setState(() {
                            final id = pessoa['usuarioId'] as String;
                            if (marcado == true) {
                              _selecionados.add(id);
                            } else {
                              _selecionados.remove(id);
                            }
                          }),
                  ),
              ],
            ],
            const SizedBox(height: 14),
            FilledButton(
              onPressed: pessoas.isNotEmpty && (_todos || temSelecao)
                  ? () => _revisar(pessoas)
                  : null,
              child: const Text('Revisar compartilhamento'),
            ),
          ],
        );
      },
    ),
  );
}

class _RevisarEnvioConversaTela extends StatefulWidget {
  const _RevisarEnvioConversaTela({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.formato,
    required this.todos,
    required this.destinatarios,
  });

  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final _FormatoEnvio formato;
  final bool todos;
  final List<Dados> destinatarios;

  @override
  State<_RevisarEnvioConversaTela> createState() =>
      _RevisarEnvioConversaTelaState();
}

class _RevisarEnvioConversaTelaState extends State<_RevisarEnvioConversaTela> {
  bool _enviando = false;
  String? _erro;

  Future<void> _enviar() async {
    if (_enviando || (!widget.todos && widget.destinatarios.isEmpty)) return;
    setState(() {
      _enviando = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('POST', widget.rota, {
        'modo': widget.formato.codigo,
        // A API interpreta a lista vazia como envio para a realidade inteira.
        'destinatarios': [
          if (!widget.todos)
            for (final pessoa in widget.destinatarios) pessoa['usuarioId'],
        ],
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _enviando = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_enviando,
    child: Scaffold(
      appBar: AppBar(title: const Text('Revisar compartilhamento')),
      body: ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  widget.titulo,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 10),
                Text(
                  widget.formato.titulo,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                Text(widget.formato.descricao),
                const Divider(height: 28),
                if (widget.todos)
                  const Text('Público: todos os participantes da realidade.')
                else ...[
                  Text('Destinatários: ${widget.destinatarios.length}'),
                  for (final pessoa in widget.destinatarios)
                    Text(pessoa['nomeExibicao'] as String),
                ],
              ],
            ),
          ),
          if (_erro case final String erro) ...[
            const SizedBox(height: 12),
            Aviso(erro, erro: true),
          ],
          const SizedBox(height: 12),
          AcaoPrincipal(
            'Confirmar compartilhamento',
            ocupado: _enviando,
            acao: _enviar,
          ),
        ],
      ),
    ),
  );
}
