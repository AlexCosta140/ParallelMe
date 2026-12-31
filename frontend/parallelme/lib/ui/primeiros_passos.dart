import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

part 'guia_onboarding.dart';

const _rota = 'api/usuarios/me/onboarding';

Future<void> _gravarAcaoOnboarding(ParallelMeApi api, Dados etapa, String acao) async {
  await api.gravar('POST', '$_rota/${etapa['etapaOnboardingId']}/acao', {
    'acao': acao,
    if (acao == 'REABRIR')
      'quantidadeReaberturasEsperada': etapa['quantidadeReaberturas'],
  });
}

double _progresso(Dados dados) =>
    (dados['percentualProgresso'] as num? ?? 0).clamp(0, 100) / 100;

class CartaoPrimeirosPassos extends StatelessWidget {
  const CartaoPrimeirosPassos({
    super.key,
    required this.api,
    required this.progresso,
    this.aoVoltar,
  });

  final ParallelMeApi api;
  final Dados progresso;
  final VoidCallback? aoVoltar;

  @override
  Widget build(BuildContext context) => Card(
    child: ListTile(
      leading: const Icon(Icons.explore_outlined, color: violeta),
      title: const Text('Primeiros passos'),
      subtitle: Text('${(_progresso(progresso) * 100).round()}% concluído'),
      trailing: const Icon(Icons.chevron_right_rounded),
      onTap: () async {
        await Navigator.of(context).push<void>(
          MaterialPageRoute(builder: (_) => PrimeirosPassosTela(api: api)),
        );
        if (context.mounted) aoVoltar?.call();
      },
    ),
  );
}

class PrimeirosPassosTela extends StatefulWidget {
  const PrimeirosPassosTela({super.key, required this.api});

  final ParallelMeApi api;

  @override
  State<PrimeirosPassosTela> createState() => _PrimeirosPassosTelaState();
}

class _PrimeirosPassosTelaState extends State<PrimeirosPassosTela> {
  late Future<Dados> _dados = widget.api.obter(_rota);
  void _atualizar() => setState(() => _dados = widget.api.obter(_rota));

  Future<void> _abrirEtapa(Dados etapa) async {
    final mudou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _DetalhesPrimeirosPassosTela(api: widget.api, etapa: etapa),
      ),
    );
    if (mudou == true && mounted) _atualizar();
  }

  Future<void> _abrirGuia(List<Dados> etapas) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => _GuiaOnboardingTela(api: widget.api, etapas: etapas),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Primeiros passos')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) => ColunaCentral(
        largura: 720,
        children: [
          Text(
            'Seu progresso',
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 10),
          LinearProgressIndicator(
            value: _progresso(dados),
            semanticsLabel: 'Progresso dos primeiros passos',
          ),
          const SizedBox(height: 8),
          Text('${(_progresso(dados) * 100).round()}% concluído'),
          const SizedBox(height: 14),
          if (lista(dados['etapas']).isEmpty)
            const Aviso('Nenhuma etapa disponível.'),
          if (lista(dados['etapas']).isNotEmpty)
            FilledButton.icon(
              onPressed: () => _abrirGuia(lista(dados['etapas'])),
              icon: const Icon(Icons.explore_outlined),
              label: const Text('Abrir apresentação guiada'),
            ),
          for (final etapa in lista(dados['etapas'])) _cartaoEtapa(etapa),
        ],
      ),
    ),
  );

  Widget _cartaoEtapa(Dados etapa) => Padding(
    padding: const EdgeInsets.only(bottom: 10),
    child: Card(
      child: ListTile(
        leading: const Icon(Icons.task_alt_rounded),
        title: Text(etapa['nome'] as String),
        subtitle: Text(_situacaoEtapa(etapa['status'])),
        trailing: const Icon(Icons.chevron_right_rounded),
        onTap: () => _abrirEtapa(etapa),
      ),
    ),
  );
}

String _situacaoEtapa(Object? status) => switch (status) {
  'CONCLUIDA' => 'Concluída',
  'IGNORADA' => 'Pulada',
  'EM_ANDAMENTO' => 'Em andamento',
  _ => 'Pendente',
};

class _DetalhesPrimeirosPassosTela extends StatefulWidget {
  const _DetalhesPrimeirosPassosTela({required this.api, required this.etapa});

  final ParallelMeApi api;
  final Dados etapa;

  @override
  State<_DetalhesPrimeirosPassosTela> createState() =>
      _DetalhesPrimeirosPassosTelaState();
}

class _DetalhesPrimeirosPassosTelaState
    extends State<_DetalhesPrimeirosPassosTela> {
  bool _ocupado = false;
  String? _erro;

  Future<void> _aplicar(String acao) async {
    if (_ocupado) return;
    final etapa = widget.etapa;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar situação dos primeiros passos',
      item: etapa['titulo'] as String? ?? 'Etapa selecionada',
      efeito:
          'A situação da etapa será atualizada na lista de primeiros passos.',
      confirmar: 'Atualizar etapa',
      icone: Icons.checklist_rounded,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await _gravarAcaoOnboarding(widget.api, etapa, acao);
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) {
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final etapa = widget.etapa;
    final status = etapa['status'];
    return PopScope(
      canPop: !_ocupado,
      child: Scaffold(
        appBar: AppBar(title: const Text('Detalhes da etapa inicial')),
        body: ColunaCentral(
          largura: 680,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    etapa['nome'] as String,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 8),
                  if (etapa['descricao'] case final String descricao)
                    SelectableText(descricao),
                  const SizedBox(height: 8),
                  Wrap(
                    spacing: 8,
                    children: [
                      Chip(label: Text(_situacaoEtapa(status))),
                      Chip(
                        label: Text(
                          etapa['obrigatoria'] == true
                              ? 'Obrigatória'
                              : 'Opcional',
                        ),
                      ),
                    ],
                  ),
                  for (final (campo, rotulo) in const [
                    ('dataInicio', 'Iniciada em'),
                    ('dataConclusao', 'Concluída em'),
                    ('dataIgnorada', 'Pulada em'),
                    ('dataReabertura', 'Retomada em'),
                  ])
                    if (etapa[campo] case final String data)
                      Text('$rotulo ${horarioFormatado(context, data)}'),
                ],
              ),
            ),
            if (_erro case final String erro) ...[
              const SizedBox(height: 12),
              Aviso(erro, erro: true),
            ],
            const SizedBox(height: 14),
            if (status == 'IGNORADA')
              AcaoPrincipal(
                'Retomar etapa',
                ocupado: _ocupado,
                acao: () => _aplicar('REABRIR'),
              )
            else if (status != 'CONCLUIDA') ...[
              AcaoPrincipal(
                'Marcar como concluída',
                ocupado: _ocupado,
                acao: () => _aplicar('CONCLUIR'),
              ),
              if (etapa['permitePular'] == true && etapa['obrigatoria'] != true)
                TextButton(
                  onPressed: _ocupado ? null : () => _aplicar('PULAR'),
                  child: const Text('Pular etapa'),
                ),
            ],
          ],
        ),
      ),
    );
  }
}
