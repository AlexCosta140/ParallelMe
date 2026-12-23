import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';

const _rota = 'api/usuarios/me/onboarding';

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
  bool _ocupado = false;
  String? _erro;

  void _atualizar() => setState(() => _dados = widget.api.obter(_rota));

  Future<void> _etapa(Dados etapa, String acao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar(
        'POST',
        '$_rota/${etapa['etapaOnboardingId']}/acao',
        {
          'acao': acao,
          if (acao == 'REABRIR')
            'quantidadeReaberturasEsperada': etapa['quantidadeReaberturas'],
        },
      );
      if (mounted) _atualizar();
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
            if (_erro case final String erro) Aviso(erro, erro: true),
            if (lista(dados['etapas']).isEmpty)
              const Aviso('Nenhuma etapa disponível.'),
            for (final etapa in lista(dados['etapas'])) _cartaoEtapa(etapa),
          ],
        ),
      ),
    ),
  );

  Widget _cartaoEtapa(Dados etapa) {
    final status = etapa['status'];
    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: PainelCosmos(
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              etapa['nome'] as String,
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (etapa['descricao'] case final String descricao) Text(descricao),
            const SizedBox(height: 8),
            if (status == 'CONCLUIDA')
              const Chip(label: Text('Concluída'))
            else if (status == 'IGNORADA')
              TextButton(
                onPressed: _ocupado ? null : () => _etapa(etapa, 'REABRIR'),
                child: const Text('Retomar etapa'),
              )
            else
              Wrap(
                spacing: 8,
                runSpacing: 8,
                children: [
                  FilledButton.tonal(
                    onPressed: _ocupado
                        ? null
                        : () => _etapa(etapa, 'CONCLUIR'),
                    child: const Text('Marcar como concluída'),
                  ),
                  if (etapa['permitePular'] == true &&
                      etapa['obrigatoria'] != true)
                    TextButton(
                      onPressed: _ocupado ? null : () => _etapa(etapa, 'PULAR'),
                      child: const Text('Pular etapa'),
                    ),
                ],
              ),
          ],
        ),
      ),
    );
  }
}
