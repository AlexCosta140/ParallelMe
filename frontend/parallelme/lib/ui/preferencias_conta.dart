import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'fuso_conta.dart';

class PreferenciasContaTela extends StatefulWidget {
  const PreferenciasContaTela({super.key, required this.api});

  final ParallelMeApi api;

  @override
  State<PreferenciasContaTela> createState() => _PreferenciasContaTelaState();
}

class _PreferenciasContaTelaState extends State<PreferenciasContaTela> {
  late Future<Dados> _dados = _carregar();
  Dados _alteracoes = {};
  bool _salvando = false;
  String? _erro;

  Future<Dados> _carregar() => widget.api.obter('api/usuarios/me/preferencias');

  void _editar(Dados base, String campo, Object? valor) => setState(() {
    if (base[campo] == valor) {
      _alteracoes.remove(campo);
    } else {
      _alteracoes[campo] = valor;
    }
    _erro = null;
  });

  Future<void> _escolherFuso(Dados base, String? atual) async {
    final fuso = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => EscolherFusoTela(atual: atual)),
    );
    if (fuso != null && mounted) _aplicarFuso(base, fuso);
  }

  void _aplicarFuso(Dados base, String? fuso) => setState(() {
    if (base['fusoHorarioAutomatico'] == (fuso == null) &&
        base['fusoHorarioId'] == fuso) {
      _alteracoes.remove('fusoHorarioAutomatico');
      _alteracoes.remove('fusoHorarioId');
    } else {
      _alteracoes['fusoHorarioAutomatico'] = fuso == null;
      _alteracoes['fusoHorarioId'] = fuso;
    }
    _erro = null;
  });

  Future<void> _salvar() async {
    if (_salvando || _alteracoes.isEmpty) return;
    final alteracoes = {..._alteracoes};
    final detalhes = <(String, String)>[
      for (final entrada in alteracoes.entries)
        switch (entrada.key) {
          'temaAplicativo' => (
            'Tema',
            switch (entrada.value) {
              'CLARO' => 'Claro',
              'ESCURO' => 'Escuro',
              _ => 'Automático',
            },
          ),
          'altoContraste' => (
            'Alto contraste',
            entrada.value == true ? 'Ativado' : 'Desativado',
          ),
          'movimentoReduzido' => (
            'Movimento reduzido',
            entrada.value == true ? 'Ativado' : 'Desativado',
          ),
          'escalaTexto' => (
            'Tamanho do texto',
            '${((entrada.value as num) * 100).round()}%',
          ),
          'fusoHorarioAutomatico' => (
            'Fuso automático',
            entrada.value == true ? 'Ativado' : 'Desativado',
          ),
          'fusoHorarioId' => (
            'Fuso horário',
            entrada.value?.toString() ?? 'Fuso do dispositivo',
          ),
          'formatoData' => ('Formato da data', entrada.value.toString()),
          'formatoRelogio' => ('Relógio', '${entrada.value} horas'),
          _ => ('Preferência atualizada', entrada.value.toString()),
        },
    ];
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar preferências da conta',
      item: 'Preferências pessoais',
      efeito: 'Os ajustes selecionados serão gravados na sua conta.',
      confirmar: 'Aplicar preferências',
      icone: Icons.tune_rounded,
      dados: detalhes,
    );
    if (!confirmou || !mounted || _salvando) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      await widget.api.salvarPreferencias(alteracoes);
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted)
        setState(() {
          _salvando = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Preferências')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (base) {
        final escolhidas = {...base, ..._alteracoes};
        final fusoAutomatico = escolhidas['fusoHorarioAutomatico'] != false;
        final fusoAtual = escolhidas['fusoHorarioId'] as String?;
        final escala = (escolhidas['escalaTexto'] as num? ?? 1)
            .clamp(.8, 2)
            .toDouble();
        return ColunaCentral(
          largura: 740,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    'Aparência',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  const SizedBox(height: 14),
                  _lista(
                    rotulo: 'Tema',
                    valor: escolhidas['temaAplicativo'] as String,
                    opcoes: const {
                      'AUTO': 'Automático',
                      'CLARO': 'Claro',
                      'ESCURO': 'Escuro',
                    },
                    alterar: (valor) => _editar(base, 'temaAplicativo', valor),
                  ),
                  _opcao(
                    'Alto contraste',
                    'Realça texto e bordas.',
                    escolhidas['altoContraste'] == true,
                    (valor) => _editar(base, 'altoContraste', valor),
                  ),
                  _opcao(
                    'Movimento reduzido',
                    'Reduz animações na navegação.',
                    escolhidas['movimentoReduzido'] == true,
                    (valor) => _editar(base, 'movimentoReduzido', valor),
                  ),
                  const SizedBox(height: 8),
                  Text('Tamanho do texto · ${(escala * 100).round()}%'),
                  Slider(
                    min: .8,
                    max: 2,
                    divisions: 24,
                    value: escala,
                    label: '${(escala * 100).round()}%',
                    semanticFormatterCallback: (valor) =>
                        '${(valor * 100).round()}%',
                    onChanged: _salvando
                        ? null
                        : (valor) => _editar(
                            base,
                            'escalaTexto',
                            double.parse(valor.toStringAsFixed(2)),
                          ),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Text(
                    'Datas e horários',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  _opcao(
                    'Fuso automático',
                    'Usa o fuso do dispositivo.',
                    fusoAutomatico,
                    (usar) {
                      if (usar) {
                        _aplicarFuso(base, null);
                      } else {
                        _escolherFuso(base, fusoAtual);
                      }
                    },
                  ),
                  if (!fusoAutomatico)
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      leading: const Icon(Icons.public_rounded),
                      title: const Text('Fuso horário manual'),
                      subtitle: Text(fusoAtual ?? 'Escolher fuso'),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: _salvando
                          ? null
                          : () => _escolherFuso(base, fusoAtual),
                    ),
                  const SizedBox(height: 14),
                  _lista(
                    rotulo: 'Formato da data',
                    valor: escolhidas['formatoData'] as String,
                    opcoes: const {
                      'DD/MM/YYYY': 'Dia / mês / ano',
                      'MM/DD/YYYY': 'Mês / dia / ano',
                      'YYYY-MM-DD': 'Ano - mês - dia',
                    },
                    alterar: (valor) => _editar(base, 'formatoData', valor),
                  ),
                  const SizedBox(height: 12),
                  _lista(
                    rotulo: 'Relógio',
                    valor: escolhidas['formatoRelogio'] as int,
                    opcoes: const {12: '12 horas', 24: '24 horas'},
                    alterar: (valor) => _editar(base, 'formatoRelogio', valor),
                  ),
                ],
              ),
            ),
            const SizedBox(height: 16),
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 10),
            ],
            AcaoPrincipal(
              'Salvar preferências',
              ocupado: _salvando,
              acao: _alteracoes.isEmpty ? null : _salvar,
            ),
          ],
        );
      },
    ),
  );

  Widget _lista<T extends Object>({
    required String rotulo,
    required T valor,
    required Map<T, String> opcoes,
    required ValueChanged<T> alterar,
  }) => DropdownButtonFormField<T>(
    initialValue: opcoes.containsKey(valor) ? valor : null,
    isExpanded: true,
    decoration: InputDecoration(labelText: rotulo),
    items: [
      for (final opcao in opcoes.entries)
        DropdownMenuItem(value: opcao.key, child: Text(opcao.value)),
    ],
    onChanged: _salvando
        ? null
        : (valor) {
            if (valor != null) alterar(valor);
          },
  );

  Widget _opcao(
    String nome,
    String descricao,
    bool valor,
    ValueChanged<bool> alterar,
  ) => SwitchListTile(
    contentPadding: EdgeInsets.zero,
    title: Text(nome),
    subtitle: Text(descricao),
    value: valor,
    onChanged: _salvando ? null : alterar,
  );
}
