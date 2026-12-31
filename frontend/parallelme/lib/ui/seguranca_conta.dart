import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'funcionalidades_usuario.dart';
import 'dois_fatores.dart';

class SegurancaContaTela extends StatelessWidget {
  const SegurancaContaTela({super.key, required this.api});
  final ParallelMeApi api;

  void _abrir(BuildContext context, Widget tela) {
    Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Segurança da conta')),
    body: ColunaCentral(
      largura: 740,
      children: [
        AcessoIdentidadesUsuario(api: api),

        Card(
          child: ListTile(
            leading: Icon(
              Icons.lock_outline_rounded,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Alterar senha'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, _AlterarSenhaTela(api: api)),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.security_rounded,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Autenticação em duas etapas'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, DoisFatoresTela(api: api)),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.mail_outline_rounded,
              color: Theme.of(context).colorScheme.primary,
            ),
            title: const Text('Alterar e-mail'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, _AlterarEmailTela(api: api)),
          ),
        ),
        const SizedBox(height: 12),
        Card(
          child: ListTile(
            leading: Icon(
              Icons.devices_outlined,
              color: Theme.of(context).colorScheme.secondary,
            ),
            title: const Text('Dispositivos e sessões'),
            subtitle: const Text('Consulte e encerre acessos à sua conta.'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => _abrir(context, _SessoesTela(api: api)),
          ),
        ),
      ],
    ),
  );
}

Widget _campoSenha(
  String rotulo,
  TextEditingController controller, {
  required bool habilitado,
  bool atual = false,
  FormFieldValidator<String>? validar,
}) => TextFormField(
  controller: controller,
  enabled: habilitado,
  obscureText: true,
  maxLength: 1024,
  autocorrect: false,
  enableSuggestions: false,
  autofillHints: [atual ? AutofillHints.password : AutofillHints.newPassword],
  decoration: InputDecoration(labelText: rotulo, counterText: ''),
  validator:
      validar ??
      (valor) => valor == null || valor.isEmpty ? 'Informe a senha.' : null,
);

class _AlterarSenhaTela extends StatefulWidget {
  const _AlterarSenhaTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_AlterarSenhaTela> createState() => _AlterarSenhaTelaState();
}

class _AlterarSenhaTelaState extends State<_AlterarSenhaTela> {
  final _form = GlobalKey<FormState>();
  final _atual = TextEditingController();
  final _nova = TextEditingController();
  final _confirmar = TextEditingController();
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _atual.dispose();
    _nova.dispose();
    _confirmar.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar alteração de senha',
      item: 'Senha da conta',
      efeito: 'Depois de salvar a nova senha, você precisará entrar novamente em todos os dispositivos.',
      confirmar: 'Alterar senha',
      icone: Icons.lock_reset_rounded,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.alterarSenha(_atual.text, _nova.text);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Alterar senha')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 660,
        children: [
          const Aviso(
            'Ao salvar a nova senha, você sairá da conta em todos os dispositivos.',
          ),
          const SizedBox(height: 14),
          _campoSenha(
            'Senha atual',
            _atual,
            habilitado: !_ocupado,
            atual: true,
          ),
          const SizedBox(height: 12),
          _campoSenha('Nova senha', _nova, habilitado: !_ocupado),
          const SizedBox(height: 12),
          _campoSenha(
            'Confirme a nova senha',
            _confirmar,
            habilitado: !_ocupado,
            validar: (valor) =>
                valor == _nova.text ? null : 'As senhas precisam ser iguais.',
          ),
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal('Salvar nova senha', ocupado: _ocupado, acao: _salvar),
        ],
      ),
    ),
  );
}

class _AlterarEmailTela extends StatefulWidget {
  const _AlterarEmailTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_AlterarEmailTela> createState() => _AlterarEmailTelaState();
}

class _AlterarEmailTelaState extends State<_AlterarEmailTela> {
  final _form = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _senha = TextEditingController();
  final _codigo = TextEditingController();
  bool _confirmar = false;
  bool _ocupado = false;
  String? _erro;

  @override
  void dispose() {
    _email.dispose();
    _senha.dispose();
    _codigo.dispose();
    super.dispose();
  }

  Future<void> _avancar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final novoEmail = _email.text.trim();
    if (!_confirmar) {
      final confirmou = await revisarAcao(
        context,
        titulo: 'Revisar novo endereço de e-mail',
        item: novoEmail,
        efeito: 'O código de confirmação será enviado para este endereço.',
        confirmar: 'Enviar código',
        icone: Icons.alternate_email_rounded,
      );
      if (!confirmou || !mounted || _ocupado) return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      if (_confirmar) {
        await widget.api.confirmarAlteracaoEmail(
          novoEmail,
          _senha.text,
          _codigo.text.trim(),
        );
        return;
      }
      await widget.api.gravar('POST', 'api/usuarios/me/email/solicitar', {
        'novoEmail': novoEmail,
        'senhaAtual': _senha.text,
      });
      if (mounted)
        setState(() {
          _senha.clear();
          _confirmar = true;
          _ocupado = false;
        });
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Alterar e-mail')),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 660,
        children: [
          Aviso(
            _confirmar
                ? 'Se o endereço estiver disponível, você receberá um código nele. Após a confirmação, entre de novo com o novo e-mail.'
                : 'Informe o novo endereço e a senha atual. A troca é concluída depois que você confirmar o código.',
          ),
          const SizedBox(height: 14),
          TextFormField(
            controller: _email,
            enabled: !_ocupado,
            readOnly: _confirmar,
            keyboardType: TextInputType.emailAddress,
            autocorrect: false,
            maxLength: 320,
            textCapitalization: TextCapitalization.none,
            decoration: const InputDecoration(labelText: 'Novo e-mail'),
            validator: (valor) =>
                RegExp(r'^[^\s@]+@[^\s@]+$').hasMatch(valor?.trim() ?? '')
                ? null
                : 'Informe um e-mail válido.',
          ),
          const SizedBox(height: 10),
          _campoSenha(
            'Senha atual',
            _senha,
            habilitado: !_ocupado,
            atual: true,
          ),
          if (_confirmar) ...[
            const SizedBox(height: 12),
            TextFormField(
              controller: _codigo,
              enabled: !_ocupado,
              maxLength: 6,
              inputFormatters: [FilteringTextInputFormatter.digitsOnly],
              keyboardType: TextInputType.number,
              decoration: const InputDecoration(
                labelText: 'Código de seis dígitos',
              ),
              validator: (valor) =>
                  (valor?.length ?? 0) == 6 ? null : 'Informe os seis dígitos.',
            ),
          ],
          const SizedBox(height: 16),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal(
            _confirmar ? 'Confirmar novo e-mail' : 'Solicitar código',
            ocupado: _ocupado,
            acao: _avancar,
          ),
          if (_confirmar)
            TextButton(
              onPressed: _ocupado
                  ? null
                  : () => setState(() {
                      _confirmar = false;
                      _codigo.clear();
                      _erro = null;
                    }),
              child: const Text('Voltar à solicitação do código'),
            ),
        ],
      ),
    ),
  );
}

class _SessoesTela extends StatefulWidget {
  const _SessoesTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_SessoesTela> createState() => _SessoesTelaState();
}

class _SessoesTelaState extends State<_SessoesTela> {
  int _versao = 0;
  bool _ocupado = false;
  String? _erro;

  Future<void> _encerrarTodas() async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Revisar encerramento de todas as sessões',
          item: 'Todos os dispositivos conectados',
          efeito:
              'Você sairá da conta em todos os dispositivos, incluindo este.',
          confirmar: 'Encerrar todas as sessões',
          icone: Icons.devices_outlined,
        ) ||
        !mounted ||
        _ocupado) {
      return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.sairEmTodosDispositivos();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _abrirDetalhe(Dados item, String titulo) async {
    final encerrou = await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) =>
            _DetalheSessaoTela(api: widget.api, sessao: item, titulo: titulo),
      ),
    );
    if (encerrou != true || !mounted) return;
    setState(() => _versao++);
    ScaffoldMessenger.of(context)
        .showSnackBar(const SnackBar(content: Text('Sessão encerrada.')));
  }

  String _identificarSessao(String? agente) {
    if (agente == null || agente.isEmpty)
      return 'Dispositivo sem identificação';
    final plataforma = switch (agente) {
      _ when agente.contains('Android') => 'Android',
      _ when agente.contains('iPhone') => 'iPhone',
      _ when agente.contains('iPad') => 'iPad',
      _ when agente.contains('Windows') => 'Windows',
      _ when agente.contains('Macintosh') => 'macOS',
      _ when agente.contains('Linux') => 'Linux',
      _ => null,
    };
    final navegador = switch (agente) {
      _ when agente.contains('Edg') => 'Edge',
      _ when agente.contains('OPR/') => 'Opera',
      _ when agente.contains('Firefox') || agente.contains('FxiOS') =>
        'Firefox',
      _ when agente.contains('Chrome') || agente.contains('CriOS') => 'Chrome',
      _ when agente.contains('Safari') => 'Safari',
      _ => null,
    };
    return [navegador, plataforma].whereType<String>().isEmpty
        ? 'Aplicativo ou navegador'
        : [navegador, plataforma].whereType<String>().join(' · ');
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Dispositivos e sessões'),
      actions: [
        IconButton(
          tooltip: 'Atualizar sessões',
          icon: const Icon(Icons.refresh_rounded),
          onPressed: _ocupado
              ? null
              : () => setState(() {
                  _versao++;
                  _erro = null;
                }),
        ),
      ],
    ),
    body: ListaPaginada(
      api: widget.api,
      rota: 'api/autenticacao/sessoes',
      versao: _versao,
      vazia: 'Nenhuma sessão ativa disponível.',
      cabecalho: [
        Align(
          alignment: Alignment.centerLeft,
          child: OutlinedButton.icon(
            onPressed: _ocupado ? null : _encerrarTodas,
            icon: const Icon(Icons.logout_rounded),
            label: const Text('Encerrar todas as sessões'),
          ),
        ),
        const SizedBox(height: 14),
        if (_erro != null) ...[
          Aviso(_erro!, erro: true),
          const SizedBox(height: 12),
        ],
      ],
      montar: (itens) => Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          for (final item in itens)
            Padding(
              padding: const EdgeInsets.only(bottom: 10),
              child: PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    if (item['atual'] == true)
                      const Chip(label: Text('Sessão atual')),
                    Text(
                      _identificarSessao(item['userAgent'] as String?),
                      style: Theme.of(context).textTheme.titleLarge,
                    ),
                    const SizedBox(height: 8),
                    Text(
                      'Última atividade · ${horarioFormatado(context, item['ultimaAtividade'] as String)}',
                    ),
                    const SizedBox(height: 10),
                    TextButton.icon(
                      onPressed: _ocupado
                          ? null
                          : () => _abrirDetalhe(
                              item,
                              _identificarSessao(item['userAgent'] as String?),
                            ),
                      icon: const Icon(Icons.arrow_forward_rounded),
                      label: const Text('Ver sessão'),
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _DetalheSessaoTela extends StatefulWidget {
  const _DetalheSessaoTela({
    required this.api,
    required this.sessao,
    required this.titulo,
  });

  final ParallelMeApi api;
  final Dados sessao;
  final String titulo;

  @override
  State<_DetalheSessaoTela> createState() => _DetalheSessaoTelaState();
}

class _DetalheSessaoTelaState extends State<_DetalheSessaoTela> {
  bool _ocupado = false;
  String? _erro;
  bool get _atual => widget.sessao['atual'] == true;

  Future<void> _encerrar() async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Revisar encerramento de sessão',
          item: widget.titulo,
          efeito: _atual
              ? 'Você sairá da conta neste dispositivo.'
              : 'O dispositivo precisará entrar na conta novamente.',
          confirmar: 'Encerrar sessão',
          icone: Icons.devices_outlined,
          dados: [
            if (widget.sessao['ultimaAtividade'] case final String data)
              ('Última atividade', horarioFormatado(context, data)),
            if (_atual) ('Dispositivo', 'Sessão atual'),
          ],
        ) ||
        !mounted ||
        _ocupado) {
      return;
    }
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      if (_atual) {
        await widget.api.sair();
      } else {
        await widget.api.excluir(
          'api/autenticacao/sessoes/${widget.sessao['sessaoId']}',
        );
        if (mounted) Navigator.of(context).pop(true);
      }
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
      appBar: AppBar(title: const Text('Detalhes da sessão')),
      body: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                const Icon(Icons.devices_outlined, color: ciano, size: 34),
                const SizedBox(height: 12),
                Text(
                  widget.titulo,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                if (_atual) const Chip(label: Text('Sessão atual')),
                const SizedBox(height: 10),
                for (final (chave, rotulo) in const [
                  ('dataCriacao', 'Início da sessão'),
                  ('ultimaAtividade', 'Última atividade'),
                  ('dataExpiracao', 'Validade da sessão'),
                ])
                  if (widget.sessao[chave] case final String data)
                    ListTile(
                      contentPadding: EdgeInsets.zero,
                      title: Text(rotulo),
                      subtitle: Text(horarioFormatado(context, data)),
                    ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          if (_erro case final String erro) ...[
            Aviso(erro, erro: true),
            const SizedBox(height: 12),
          ],
          if (_ocupado) const LinearProgressIndicator(),
          OutlinedButton.icon(
            onPressed: _ocupado ? null : _encerrar,
            icon: const Icon(Icons.logout_rounded),
            label: const Text('Encerrar sessão'),
          ),
        ],
      ),
    ),
  );
}
