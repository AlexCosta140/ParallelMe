import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';
import 'preferencias_visuais.dart';

class EditarPerfilTela extends StatefulWidget {
  const EditarPerfilTela({super.key, required this.api, required this.perfil});

  final ParallelMeApi api;
  final Dados perfil;

  @override
  State<EditarPerfilTela> createState() => _EditarPerfilTelaState();
}

class _EditarPerfilTelaState extends State<EditarPerfilTela> {
  final _form = GlobalKey<FormState>();
  late final _nome = TextEditingController(
    text: widget.perfil['nome'] as String,
  );
  late final _sobrenome = TextEditingController(
    text: widget.perfil['sobrenome'] as String,
  );
  late DateTime _nascimento = DateTime.parse(
    widget.perfil['dataNascimento'] as String,
  );
  bool _salvando = false;
  String? _erro;

  @override
  void dispose() {
    _nome.dispose();
    _sobrenome.dispose();
    super.dispose();
  }

  Future<void> _escolherNascimento() async {
    final escolha = await showDatePicker(
      context: context,
      initialDate: _nascimento,
      firstDate: DateTime(1),
      lastDate: DateTime.now(),
      helpText: 'Data de nascimento',
    );
    if (escolha != null && mounted) setState(() => _nascimento = escolha);
  }

  Future<void> _salvar() async {
    if (_salvando || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar dados do perfil',
      item: '${_nome.text.trim()} ${_sobrenome.text.trim()}',
      efeito: 'Este nome será usado para identificar seu perfil.',
      confirmar: 'Salvar perfil',
      icone: Icons.person_outline_rounded,
    );
    if (!confirmou || !mounted || _salvando) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', 'api/usuarios/me', {
        'nome': _nome.text.trim(),
        'sobrenome': _sobrenome.text.trim(),
        'dataNascimento': diaIso(_nascimento),
      });
      if (!mounted) return;
      await mostrarFinalizacaoFluxo(
        context,
        titulo: 'Perfil atualizado',
        resumo: 'O novo nome aparecerá no seu perfil.',
        voltar: 'Voltar à conta',
        detalhes: [('Nome', '${_nome.text.trim()} ${_sobrenome.text.trim()}')],
      );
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
    appBar: AppBar(title: const Text('Editar perfil')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 690,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(
                  Icons.badge_outlined,
                  size: 34,
                  color: Theme.of(context).colorScheme.primary,
                ),
                const SizedBox(height: 10),
                Text(
                  widget.perfil['email'] as String,
                  style: Theme.of(context).textTheme.titleMedium,
                ),
                const SizedBox(height: 6),
                if (widget.perfil['dataCriacao'] case final String data)
                  Text(
                    'Conta criada em ${dataPreferida(context, DateTime.parse(data))}',
                  ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _nome,
            maxLength: 100,
            enabled: !_salvando,
            validator: obrigatorio,
            textCapitalization: TextCapitalization.words,
            textInputAction: TextInputAction.next,
            decoration: const InputDecoration(labelText: 'Nome'),
          ),
          const SizedBox(height: 10),
          TextFormField(
            controller: _sobrenome,
            maxLength: 150,
            enabled: !_salvando,
            validator: obrigatorio,
            textCapitalization: TextCapitalization.words,
            decoration: const InputDecoration(labelText: 'Sobrenome'),
          ),
          const SizedBox(height: 10),
          Card(
            child: ListTile(
              leading: const Icon(Icons.event_outlined),
              title: const Text('Data de nascimento'),
              subtitle: Text(dataPreferida(context, _nascimento)),
              trailing: const Icon(Icons.edit_outlined),
              onTap: _salvando ? null : _escolherNascimento,
            ),
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal('Salvar perfil', ocupado: _salvando, acao: _salvar),
        ],
      ),
    ),
  );
}
