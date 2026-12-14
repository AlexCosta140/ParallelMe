import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

const _rota = 'api/vidas/expurgos';

class ComprovantesExclusaoTela extends StatelessWidget {
  const ComprovantesExclusaoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comprovantes de exclusão')),
    body: ListaPaginada(
      api: api,
      rota: '$_rota/comprovantes',
      vazia: 'Nenhum comprovante de exclusão definitiva disponível.',
      montar: (registros) => Column(
        children: [
          for (final item in registros)
            Card(
              child: ListTile(
                leading: const Icon(Icons.receipt_long_outlined, color: ciano),
                title: Text(
                  horarioFormatado(context, item['concluidoEm'] as String),
                ),
                subtitle: Text("ID da realidade · ${item['vidaId']}"),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _ComprovanteExclusaoTela(
                      api: api,
                      id: item['vidaId'] as String,
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _ComprovanteExclusaoTela extends StatefulWidget {
  const _ComprovanteExclusaoTela({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_ComprovanteExclusaoTela> createState() =>
      _ComprovanteExclusaoTelaState();
}

class _ComprovanteExclusaoTelaState extends State<_ComprovanteExclusaoTela> {
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() =>
      widget.api.obter('$_rota/comprovantes/${widget.id}');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Comprovante de exclusão')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (registro) => ColunaCentral(
        largura: 760,
        children: [_ResumoComprovante(registro: registro)],
      ),
    ),
  );
}

class _ResumoComprovante extends StatelessWidget {
  const _ResumoComprovante({required this.registro});
  final Dados registro;

  @override
  Widget build(BuildContext context) {
    final pendentes = registro['objetosPendentes'] as int;
    final formato = MaterialLocalizations.of(context);
    return PainelCosmos(
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'Exclusão registrada',
            style: Theme.of(context).textTheme.headlineSmall,
          ),
          const SizedBox(height: 12),
          Text(
            "Concluída em ${horarioFormatado(context, registro['concluidoEm'] as String)}",
          ),
          Text(
            "Fim do prazo de recuperação · ${horarioFormatado(context, registro['prazo'] as String)}",
          ),
          const Divider(),
          for (final (chave, titulo) in [
            ('historias', 'Histórias'),
            ('memorias', 'Memórias'),
            ('conversas', 'Conversas'),
            ('arquivos', 'Arquivos'),
          ])
            Text('$titulo · ${formato.formatDecimal(registro[chave] as int)}'),
          if (pendentes > 0)
            Aviso(
              'Objetos com exclusão pendente no armazenamento externo · ${formato.formatDecimal(pendentes)}',
            ),
          const SizedBox(height: 12),
          const Text('Identificador da realidade'),
          SelectableText(registro['vidaId'] as String),
        ],
      ),
    );
  }
}

class SituacaoExclusaoTela extends StatefulWidget {
  const SituacaoExclusaoTela({
    super.key,
    required this.api,
    required this.id,
    required this.nome,
  });
  final ParallelMeApi api;
  final String id;
  final String nome;

  @override
  State<SituacaoExclusaoTela> createState() => _SituacaoExclusaoTelaState();
}

class _SituacaoExclusaoTelaState extends State<SituacaoExclusaoTela> {
  late Future<({Dados dados, bool comprovante})?> _dados = _carregar();

  Future<({Dados dados, bool comprovante})?> _carregar() async {
    try {
      final dados = await widget.api.obter('$_rota/pendentes/${widget.id}');
      return (dados: dados, comprovante: false);
    } on ApiFalha catch (erro) {
      if (erro.status != 404) rethrow;
    }
    try {
      final dados = await widget.api.obter('$_rota/comprovantes/${widget.id}');
      return (dados: dados, comprovante: true);
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  void _atualizar() => setState(() => _dados = _carregar());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Andamento da exclusão'),
      actions: [
        IconButton(
          tooltip: 'Atualizar situação',
          onPressed: _atualizar,
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura<({Dados dados, bool comprovante})?>(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (retorno) => ColunaCentral(
        largura: 760,
        children: [
          if (retorno == null)
            const Aviso(
              'Nenhuma exclusão disponível para acompanhamento nesta realidade.',
            )
          else if (retorno.comprovante)
            _ResumoComprovante(registro: retorno.dados)
          else
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    widget.nome,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  Text(switch (retorno.dados['estado']) {
                    'EM_RECUPERACAO' => 'No prazo de recuperação',
                    'APTO' => 'Aguardando exclusão definitiva',
                    'GERACAO_EM_PROCESSAMENTO' =>
                      'Aguardando o fim de um processamento',
                    'ARQUIVO_REQUER_REVISAO' =>
                      'Aguardando revisão de arquivos',
                    _ => 'Situação indisponível',
                  }),
                  const SizedBox(height: 8),
                  Text(
                    "Solicitada em ${horarioFormatado(context, retorno.dados['solicitadoEm'] as String)}",
                  ),
                  Text(
                    "Fim do prazo de recuperação · ${horarioFormatado(context, retorno.dados['prazo'] as String)}",
                  ),
                ],
              ),
            ),
        ],
      ),
    ),
  );
}
