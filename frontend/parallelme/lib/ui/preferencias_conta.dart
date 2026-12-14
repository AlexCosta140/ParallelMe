import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';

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

  Future<void> _salvar() async {
    if (_salvando || _alteracoes.isEmpty) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      await widget.api.salvarPreferencias({..._alteracoes});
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
