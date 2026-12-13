# Amanda — reconstrução independente em Godot

Este projeto inicia um port nativo para Linux usando Godot 4.8. Ele não usa Unity como motor de execução e não inclui `UnityPlayer.dll`, Wine ou Proton.

## Estado atual

Esta é a primeira base jogável do port, não uma conversão concluída de toda a campanha. Já contém:

- renderização 3D pelo renderizador **Compatibility** do Godot;
- ambiente inicial explorável em primeira pessoa;
- movimento WASD, câmera pelo mouse e interação com a TV usando E;
- seletor das cinco versões recuperadas;
- biblioteca que procura imagens e áudios exportados e permite reproduzir os áudios compatíveis;
- importação separada dos recursos extraídos de cada versão.

As cenas Unity, scripts MonoBehaviour, animações, sequências de vídeo e lógica original ainda precisam ser reconstruídos em GDScript e cenas Godot. O objetivo é preservar os dados recuperados e recriar o comportamento sem carregar o Unity Player.

## Requisitos de execução

- Linux x86_64;
- GPU/driver com OpenGL 3.3 ou OpenGL ES 3.0 compatível;
- Godot 4.8 usado para editar o projeto (o executável exportado não exige o editor).

O renderizador Compatibility foi escolhido para ampliar a compatibilidade com GPUs mais antigas. Isso reduz a exigência de Vulkan, mas não elimina a necessidade de um driver gráfico funcional.

## Abrir e executar

1. Instale/extraia o Godot 4.8 Standard para Linux.
2. Abra `project.godot` na pasta deste projeto.
3. Pressione F6/F7 ou use Executar Projeto.

O projeto pode ser executado sem os recursos recuperados, mas a biblioteca ficará vazia. O workflow Linux baixa o artefato da recuperação mais recente e importa os formatos de imagem, áudio e modelo que o Godot reconhece.

## Recuperação e importação

Execute localmente:

```bash
python3 ../../tools/import_unityrift_assets.py --recovery /caminho/para/Amanda-Deep-Recovery --project .
```

A importação cria `assets/recovered/<versão>/` e `assets/recovery_manifest.json`. Arquivos brutos não são inseridos cegamente no pacote executável; só formatos compatíveis e úteis são importados para o projeto.

## Próximas etapas do port

1. Analisar os dumps MonoBehaviour e as DLLs descompiladas para reconstruir a lógica do jogo.
2. Recriar salas, objetos, colisões, interações e progressão das fitas.
3. Converter e ligar as sequências de vídeo/áudio originais ao televisor.
4. Recriar animações, materiais e efeitos visuais com equivalentes Godot.
5. Testar cada versão e comparar o comportamento com as builds originais.

O pacote inicial deve ser tratado como protótipo técnico. Ele não deve ser anunciado como uma reprodução fiel ou completa até essas etapas serem implementadas e testadas.
