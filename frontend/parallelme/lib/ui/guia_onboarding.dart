part of 'primeiros_passos.dart';

class _GuiaOnboardingTela extends StatefulWidget {
  const _GuiaOnboardingTela({required this.api, required this.etapas});

  final ParallelMeApi api;
  final List<Dados> etapas;

  @override
  State<_GuiaOnboardingTela> createState() => _GuiaOnboardingTelaState();
}

class _GuiaOnboardingTelaState extends State<_GuiaOnboardingTela> {
  late final _etapas = widget.etapas.map((etapa) => {...etapa}).toList();
  late int _posicao = _inicio();
  bool _ocupada = false;
  String? _erro;

  static bool _pendente(Dados etapa) =>
      etapa['status'] == 'NAO_INICIADA' || etapa['status'] == 'EM_ANDAMENTO';

  int _inicio() {
    final pendente = _etapas.indexWhere(_pendente);
    return pendente < 0 ? 0 : pendente;
  }

  void _mover(int direcao) => setState(() {
    _posicao += direcao;
    _erro = null;
  });

  Future<void> _registrar(String acao, String status) async {
    if (_ocupada) return;
    final etapa = _etapas[_posicao];
    setState(() {
      _ocupada = true;
      _erro = null;
    });

    try {
      await _gravarAcaoOnboarding(widget.api, etapa, acao);
      if (!mounted) return;
      setState(() {
        etapa['status'] = status;
        if (_posicao + 1 < _etapas.length) _posicao++;
      });
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupada = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final etapa = _etapas[_posicao];
    final pendente = _pendente(etapa);
    final ultima = _posicao == _etapas.length - 1;
    return PopScope(
      canPop: !_ocupada,
      child: Scaffold(
        appBar: AppBar(title: const Text('Apresentação guiada')),
        body: ColunaCentral(
          largura: 720,
          children: [
            Text('Etapa ${_posicao + 1} de ${_etapas.length}'),
            const SizedBox(height: 8),
            LinearProgressIndicator(
              value: (_posicao + 1) / _etapas.length,
              semanticsLabel: 'Posição no guia',
            ),
            const SizedBox(height: 16),
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  const Icon(Icons.explore_outlined, color: ciano, size: 34),
                  const SizedBox(height: 12),
                  Text(
                    etapa['nome'] as String,
                    style: Theme.of(context).textTheme.headlineMedium,
                  ),
                  if (etapa['descricao'] case final String descricao
                      when descricao.isNotEmpty) ...[
                    const SizedBox(height: 8),
                    Text(descricao),
                  ],
                  const SizedBox(height: 8),
                  Chip(label: Text(_situacaoEtapa(etapa['status']))),
                ],
              ),
            ),
            if (_erro case final String erro) Aviso(erro, erro: true),
            const SizedBox(height: 12),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                if (_posicao > 0)
                  OutlinedButton(
                    onPressed: _ocupada ? null : () => _mover(-1),
                    child: const Text('Anterior'),
                  ),
                if (pendente)
                  FilledButton(
                    onPressed: _ocupada
                        ? null
                        : () => _registrar('CONCLUIR', 'CONCLUIDA'),
                    child: Text(_ocupada ? 'Salvando…' : 'Marcar como concluída'),
                  ),
                if (pendente &&
                    etapa['permitePular'] == true &&
                    etapa['obrigatoria'] != true)
                  OutlinedButton(
                    onPressed: _ocupada
                        ? null
                        : () => _registrar('PULAR', 'IGNORADA'),
                    child: const Text('Pular etapa'),
                  ),
                TextButton(
                  onPressed: _ocupada
                      ? null
                      : ultima
                      ? () => Navigator.of(context).pop()
                      : () => _mover(1),
                  child: Text(ultima ? 'Voltar aos primeiros passos' : 'Próxima'),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
