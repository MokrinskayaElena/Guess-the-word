// // See https://aka.ms/new-console-template for more information

using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using Telegram.Bot.Types.ReplyMarkups;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Npgsql;

class Program
{
    static TelegramBotClient botClient;
    static string secretWord;

    static char[] progress;
    static HashSet<char> guessedLetters;
    static int mistakesLeft;
    const int maxMistakes = 6;

    static bool gameActive = false;

    static async Task Main()
    {
        botClient = new TelegramBotClient("8228516717:AAEFhDrmLKwC3TJQ38w7eQNuMy1c90N15Bw");

        var me = await botClient.GetMeAsync();
        Console.WriteLine($"Бот @{me.Username} запущен");

        var cts = new CancellationTokenSource();

        botClient.StartReceiving(
            updateHandler: HandleUpdateAsync,
            pollingErrorHandler: HandleErrorAsync,
            cancellationToken: cts.Token);

        Console.WriteLine("Нажмите Enter для остановки бота");
        Console.ReadLine();

        cts.Cancel();
    }
    static string GetRandomWordFromDb()
    {
        string connectionString = "Host=localhost;Username=botuser;Password=1479;Database=guessing_game";

        using (var conn = new NpgsqlConnection(connectionString))
        {
            conn.Open();

            using (var cmd = new NpgsqlCommand("SELECT word FROM words ORDER BY RANDOM() LIMIT 1", conn))
            {
                var result = cmd.ExecuteScalar();
                return result?.ToString();
            }
        }
    }


    static async Task HandleUpdateAsync(ITelegramBotClient bot, Update update, CancellationToken cancellationToken)
    {
        if (update.Type != UpdateType.Message || update.Message.Text == null) 
            return;

        var chatId = update.Message.Chat.Id;
        var text = update.Message.Text.ToLower().Trim();

        // Обработка кнопок и команд
        if (text == "/start")
        {
            await SendWelcomeMessage(chatId, cancellationToken);
            return;
        }

        if (text == "/stop" || text == "стоп")
        {
            if (gameActive)
            {
                gameActive = false;
                await bot.SendTextMessageAsync(chatId, "Игра завершена досрочно. Если хотите сыграть ещё, нажмите «Начать игру».", 
                    replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
            }
            else
            {
                await bot.SendTextMessageAsync(chatId, "Игра не запущена. Нажмите «Начать игру», чтобы начать.", 
                    replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
            }
            return;
        }

        if (text == "начать игру" || text == "/newgame")
        {
            StartNewGame();
            await bot.SendTextMessageAsync(chatId, $"Игра началась! Загадано слово из {secretWord.Length} букв.\n{GetProgressString()}\n" +
                $"У вас {mistakesLeft} попыток. Вводите буквы или попробуйте угадать слово целиком.",
                cancellationToken: cancellationToken);
            gameActive = true;
            return;
        }

        if (!gameActive)
        {
            await bot.SendTextMessageAsync(chatId, "Игра не запущена. Нажмите «Начать игру», чтобы начать.", 
                replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
            return;
        }

        // Если игра активна — обрабатывается ход
        if (text.Length == 1)
        {
            char letter = text[0];
            if (!char.IsLetter(letter))
            {
                await bot.SendTextMessageAsync(chatId, "Пожалуйста, вводите только буквы.", cancellationToken: cancellationToken);
                return;
            }

            if (guessedLetters.Contains(letter))
            {
                await bot.SendTextMessageAsync(chatId, $"Вы уже называли букву '{letter}'.\n{GetProgressString()}\n" +
                    $"Ошибок осталось: {mistakesLeft}", cancellationToken: cancellationToken);
                return;
            }

            guessedLetters.Add(letter);

            if (secretWord.Contains(letter))
            {
                for (int i = 0; i < secretWord.Length; i++)
                {
                    if (secretWord[i] == letter)
                        progress[i] = letter;
                }

                if (new string(progress) == secretWord)
                {
                    await bot.SendTextMessageAsync(chatId, $"🎉 Поздравляю! Вы угадали слово: {secretWord}\n" +
                        "Хотите сыграть ещё раз?", replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
                    gameActive = false;
                }
                else
                {
                    await bot.SendTextMessageAsync(chatId, $"Верно! Текущее состояние слова:\n{GetProgressString()}\n" +
                        $"Ошибок осталось: {mistakesLeft}", cancellationToken: cancellationToken);
                }
            }
            else
            {
                mistakesLeft--;
                if (mistakesLeft <= 0)
                {
                    await bot.SendTextMessageAsync(chatId, $"Игра окончена! Вы исчерпали все попытки.\n" +
                        $"Загаданное слово было: {secretWord}\nХотите сыграть ещё раз?", 
                        replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
                    gameActive = false;
                }
                else
                {
                    await bot.SendTextMessageAsync(chatId, $"Неверно! Буквы '{letter}' нет в слове.\n" +
                        $"{GetProgressString()}\nОшибок осталось: {mistakesLeft}", cancellationToken: cancellationToken);
                }
            }
        }
        else
        {
            // Проверка полной попытки угадать слово
            if (text == secretWord)
            {
                await bot.SendTextMessageAsync(chatId, $"🎉 Поздравляю! Вы угадали слово целиком: {secretWord}\n" +
                    "Хотите сыграть ещё раз?", replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
                gameActive = false;
            }
            else
            {
                mistakesLeft--;
                if (mistakesLeft <= 0)
                {
                    await bot.SendTextMessageAsync(chatId, $"Игра окончена! Вы исчерпали все попытки.\n" +
                        $"Правильное слово было: {secretWord}\nХотите сыграть ещё раз?", 
                        replyMarkup: GetStartGameKeyboard(), cancellationToken: cancellationToken);
                    gameActive = false;
                }
                else
                {
                    await bot.SendTextMessageAsync(chatId, $"Неверно! Попытка неудачна.\n{GetProgressString()}\n" +
                        $"Ошибок осталось: {mistakesLeft}", cancellationToken: cancellationToken);
                }
            }
        }
    }

    static void StartNewGame()
    {
        secretWord = GetRandomWordFromDb().ToLower();
        progress = new string('_', secretWord.Length).ToCharArray();
        guessedLetters = new HashSet<char>();
        mistakesLeft = maxMistakes;
    }

    static string GetProgressString()
    {
        return string.Join(" ", progress);
    }

    
    static async Task SendWelcomeMessage(long chatId, CancellationToken cancellationToken)
    {
        string welcomeText = "Привет! Я бот для угадывания слова.\n\n" +
                            "📌 Команды:\n" +
                            "/start - показать приветствие\n" +
                            "/stop - завершить игру\n" +
                            "Или просто нажмите кнопку «Начать игру», чтобы начать.\n\n" +
                            "Удачи!";
                        
        await botClient.SendTextMessageAsync(chatId, welcomeText,
            replyMarkup: GetStartGameKeyboard(),
            cancellationToken: cancellationToken);
    }


    static IReplyMarkup GetStartGameKeyboard()
    {
        return new ReplyKeyboardMarkup(new[]
        {
            new KeyboardButton[] { "Начать игру", "Стоп" }
        })
        {
            ResizeKeyboard = true,
            OneTimeKeyboard = true
        };
    }

    static Task HandleErrorAsync(ITelegramBotClient bot, Exception exception, CancellationToken cancellationToken)
    {
        Console.WriteLine($"Ошибка: {exception.Message}");
        return Task.CompletedTask;
    }
}
