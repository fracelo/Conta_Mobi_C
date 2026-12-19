import asyncio
import os
import re
import time
from pathlib import Path
from dotenv import load_dotenv
from google import genai
import edge_tts
from moviepy import ImageClip, AudioFileClip, concatenate_videoclips

# ================= CONFIGURAÇÕES =================
load_dotenv()
api_key = os.getenv("GEMINI_API_KEY")
if not api_key:
    raise RuntimeError("GEMINI_API_KEY não encontrada. Verifique o arquivo .env na mesma pasta do script.")

client = genai.Client(api_key=api_key)

PASTA_PROJETO = Path(r"C:\Users\house\source\repos\ContaMobi\ContaMobi\ContaMobi")
PASTA_VIEWS = PASTA_PROJETO / "Views"
PASTA_PRINTS = Path("prints")
PASTA_SAIDA = Path("saida")
PASTA_ROTEIROS = PASTA_SAIDA / "roteiros"
PASTA_AUDIOS = PASTA_SAIDA / "audios"

VOZ_TTS = "pt-BR-AntonioNeural"  # Alternativa feminina: "pt-BR-FranciscaNeural"
MODELO_GEMINI = "gemini-3.5-flash-lite"
INCLUIR_MODAIS_NO_VIDEO = False  # False = você só precisa dos prints das páginas principais

# Cria pastas de trabalho automaticamente
for pasta in (PASTA_PRINTS, PASTA_ROTEIROS, PASTA_AUDIOS):
    pasta.mkdir(parents=True, exist_ok=True)


def formatar_titulo_tela(nome_arquivo: str) -> str:
    """Converte 'ContasCorrentesPage' em 'Contas Correntes'."""
    nome = re.sub(r"(Page|Window)$", "", nome_arquivo)
    return re.sub(r"(?<!^)(?=[A-Z])", " ", nome).strip()


def listar_todas_telas() -> list[tuple[str, Path, str]]:
    telas: list[tuple[str, Path, str]] = []

    # 1. Começa sempre pela tela principal
    main_xaml = PASTA_PROJETO / "MainWindow.xaml"
    if main_xaml.exists():
        telas.append(("MainWindow", main_xaml, "Tela Inicial e Dashboard"))

    # 2. Títulos amigáveis para as telas principais
    titulos_custom = {
        "BancosPage": "Cadastro de Bancos",
        "ContasCorrentesPage": "Cadastro de Contas Correntes",
        "CategoriasPage": "Cadastro de Categorias",
        "EntidadesPage": "Cadastro de Entidades",
        "BandeirasPage": "Bandeiras de Cartão",
        "CartoesCreditoPage": "Cartões de Crédito",
        "LancamentosPage": "Lançamentos em Conta Corrente",
        "LancamentosCartaoPage": "Lançamentos em Cartões de Crédito",
        "FaturasCartaoPage": "Faturas de Cartões de Crédito",
        "ContasPRPage": "Contas a Pagar e a Receber",
        "OrcamentosPage": "Orçamento Mensal",
        "FluxoCaixaPage": "Fluxo de Caixa Projetado",
        "ProdutosPage": "Cadastro de Produtos",
        "CategoriasProdutosPage": "Categorias de Produtos",
        "PedidosVendaPage": "Pedidos de Venda e Importação Shopee",
        "SobrePage": "Sobre o Sistema e Assinatura",
    }

    # 3. Varre automaticamente todos os .xaml dentro de Views/
    if PASTA_VIEWS.exists():
        for caminho in sorted(PASTA_VIEWS.glob("*.xaml")):
            nome_chave = caminho.stem
            if not INCLUIR_MODAIS_NO_VIDEO and nome_chave.endswith("Window"):
                continue

            titulo = titulos_custom.get(nome_chave, formatar_titulo_tela(nome_chave))
            telas.append((nome_chave, caminho, titulo))

    return telas


def encontrar_print(nome_chave: str) -> Path | None:
    """Procura o print da tela aceitando variações de nome e extensão."""
    extensoes = (".png", ".jpg", ".jpeg", ".webp")
    nomes_possiveis = [
        nome_chave,
        f"{nome_chave}.xaml",
        re.sub(r"(Page|Window)$", "", nome_chave),
    ]

    for nome in nomes_possiveis:
        for ext in extensoes:
            candidato = PASTA_PRINTS / f"{nome}{ext}"
            if candidato.exists():
                return candidato
    return None


def carregar_modais_vinculados(codigo_cs: str) -> str:
    """Detecta janelas (*Window) abertas pela página no C# e lê o XAML delas."""
    nomes_modais = sorted(set(re.findall(r"\bnew\s+([A-Za-z0-9_]+Window)\s*\(", codigo_cs)))
    blocos = []

    for nome_modal in nomes_modais:
        caminho_modal = PASTA_VIEWS / f"{nome_modal}.xaml"
        if caminho_modal.exists():
            conteudo = caminho_modal.read_text(encoding="utf-8", errors="ignore")[:6000]
            blocos.append(f"=== MODAL VINCULADO: {nome_modal} ===\n{conteudo}")

    return "\n\n".join(blocos)


def gerar_roteiro_tela(nome_chave: str, caminho_xaml: Path, titulo_amigavel: str) -> str:
    arquivo_roteiro = PASTA_ROTEIROS / f"{nome_chave}.txt"
    if arquivo_roteiro.exists():
        print(f"[CACHE] Roteiro já existe: {arquivo_roteiro.name}")
        return arquivo_roteiro.read_text(encoding="utf-8")

    codigo_xaml = caminho_xaml.read_text(encoding="utf-8", errors="ignore")
    caminho_cs = caminho_xaml.with_suffix(".xaml.cs")
    codigo_cs = caminho_cs.read_text(encoding="utf-8", errors="ignore") if caminho_cs.exists() else ""

    modais_xaml = carregar_modais_vinculados(codigo_cs)
    secao_modais = f"\n\n{modais_xaml}" if modais_xaml else ""

    prompt = f"""
Você é um instrutor didático gravando um tutorial em vídeo para usuários do sistema financeiro "Conta Mobi".
Analise o código XAML, o C# e eventuais janelas de inclusão/edição vinculadas à tela "{titulo_amigavel}" abaixo e escreva UM ROTEIRO DE NARRAÇÃO em português brasileiro.

Regras obrigatórias:
- Linguagem simples, direta e natural, pronta para ser lida em voz alta.
- NÃO mencione nomes de classes, XAML, C#, SQLite, eventos ou código-fonte.
- Explique para que serve a tela, os principais filtros/campos, os botões de ação e atalhos de teclado úteis (como F2, F3, F6, Ctrl+Shift+S) se existirem.
- Se houver janelas vinculadas de inclusão, edição ou baixa, resuma de forma prática o que o usuário preenche nelas ao clicar em Novo/Editar/Baixar.
- Tempo estimado de leitura: entre 40 e 75 segundos (cerca de 100 a 180 palavras).
- Sem formatação Markdown (sem **, #, - ou emojis), apenas texto corrido dividido em parágrafos curtos.

=== XAML DA TELA PRINCIPAL ===
{codigo_xaml[:12000]}

=== CODE-BEHIND ===
{codigo_cs[:8000]}
{secao_modais}
"""

    print(f"[GEMINI] Gerando roteiro para {titulo_amigavel}...")
    resposta = None
    for tentativa in range(1, 5):
        try:
            resposta = client.models.generate_content(
                model=MODELO_GEMINI,
                contents=prompt,
            )
            break
        except Exception as erro:
            if tentativa == 4 or ("503" not in str(erro) and "UNAVAILABLE" not in str(erro)):
                raise
            espera = tentativa * 5
            print(f"[RETRY] Servidor ocupado (503). Tentando novamente em {espera}s ({tentativa}/4)...")
            time.sleep(espera)

    texto = (resposta.text or "").strip() if resposta else ""
    arquivo_roteiro.write_text(texto, encoding="utf-8")
    return texto


async def gerar_audio_tts(nome_chave: str, texto: str) -> Path:
    arquivo_audio = PASTA_AUDIOS / f"{nome_chave}.mp3"
    if arquivo_audio.exists():
        print(f"[CACHE] Áudio já existe: {arquivo_audio.name}")
        return arquivo_audio

    print(f"[TTS] Gerando narração: {arquivo_audio.name}...")
    communicate = edge_tts.Communicate(texto, VOZ_TTS)
    await communicate.save(str(arquivo_audio))
    return arquivo_audio


async def processar_todas_telas():
    telas = listar_todas_telas()
    print(f"[INFO] {len(telas)} tela(s) encontrada(s) no projeto.\n")

    clips = []

    for nome_chave, caminho_xaml, titulo in telas:
        if not caminho_xaml.exists():
            print(f"[AVISO] XAML não encontrado, pulando: {caminho_xaml}")
            continue

        caminho_print = encontrar_print(nome_chave)
        if caminho_print is None:
            print(f"[AVISO] Print ausente para '{nome_chave}' em '{PASTA_PRINTS}', pulando '{titulo}'.")
            continue

        roteiro = gerar_roteiro_tela(nome_chave, caminho_xaml, titulo)
        caminho_audio = await gerar_audio_tts(nome_chave, roteiro)

        audio_clip = AudioFileClip(str(caminho_audio))
        img_clip = (
            ImageClip(str(caminho_print))
            .with_duration(audio_clip.duration)
            .with_audio(audio_clip)
        )
        clips.append(img_clip)

    if not clips:
        print("\nNenhum clipe foi gerado. Verifique se os arquivos de imagem estão na pasta 'prints/'.")
        return

    video_final_path = PASTA_SAIDA / "video_tutorial_contamobi.mp4"
    print(f"\n[VIDEO] Renderizando {video_final_path} ({len(clips)} telas)...")
    video_final = concatenate_videoclips(clips, method="compose")
    video_final.write_videofile(
        str(video_final_path),
        fps=24,
        codec="libx264",
        audio_codec="aac",
    )

    for c in clips:
        c.close()
    video_final.close()
    print(f"\n[CONCLUIDO] Vídeo salvo em: {video_final_path.resolve()}")


if __name__ == "__main__":
    asyncio.run(processar_todas_telas())