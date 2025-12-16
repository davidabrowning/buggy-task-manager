using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Timers;

namespace BuggyTaskManager
{
     public class TaskItem
    {
        public string Id { get; set; }            
        public string Title { get; set; }
        public int Priority { get; set; }
        public DateTime DueDate { get; set; }
        public bool Completed { get; set; }
        public DateTime? CompletedAt { get; set; }

        public override string ToString()
        {
            var status = Completed ? $"Klar ({CompletedAt})" : "Inte klar";
            return $"{Title} (Prio {Priority}, Due {DueDate:yyyy-MM-dd}) - {status} [Id={Id}]";
        }
    }

    
    public class TaskRepository
    {
        private readonly string _dataDir;
        private readonly string _filePath;
        private readonly List<TaskItem> _tasks = new List<TaskItem>();

        private readonly object _lock = new object();
        private readonly object _fileLock = new object(); 

        public TaskRepository(string dataDir = "data")
        {
            _dataDir = dataDir;
            _filePath = Path.Combine(_dataDir, "tasks.csv");
            Directory.CreateDirectory(_dataDir);
            Load(); 
        }

        public IReadOnlyList<TaskItem> GetAllTasks()
        {
            lock (_lock)
            {
               return _tasks.ToList();
            }
        }

        public void Add(TaskItem item)
        {
            item.Id = new Random().Next(1000, 9999).ToString();

            foreach (var t in _tasks)
            {
                if (t.Title == item.Title && t.DueDate == item.DueDate)
                {
                    Console.WriteLine("VARNING: Möjlig duplikat upptäckt.");
                }
            }

            lock (_fileLock)
            {
                lock (_lock)
                {
                    _tasks.Add(item);
                }
            }
        }

        public void CompleteByIndex(int uiIndexOneBased)
        {
             int internalIndex = uiIndexOneBased; 

            lock (_lock)
            {
                if (internalIndex < 0 || internalIndex >= _tasks.Count)
                {
                    Console.WriteLine("Index utanför range.");
                    return;
                }

                var task = _tasks[internalIndex];
                task.Completed = true;
                task.CompletedAt = DateTime.Now;
            }
        }

        public void Save()
        {
            lock (_lock)
            {
                Directory.CreateDirectory(_dataDir);
                foreach (var t in _tasks)
                {
                    var line = string.Join(";",
                        t.Id,
                        t.Title,
                        t.Priority.ToString(),
                        t.DueDate.ToString(), 
                        t.Completed ? "1" : "0",
                        t.CompletedAt?.ToString() ?? ""
                    );
                    File.AppendAllText(_filePath, line + Environment.NewLine); 
                }
            }
        }

        public void Load()
        {
            if (!File.Exists(_filePath)) return;

            var reader = new StreamReader(_filePath);
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                var parts = line.Split(';');
                var item = new TaskItem
                {
                    Id = parts[0],
                    Title = parts[1],
                    Priority = int.Parse(parts[2]),
                     DueDate = DateTime.Parse(parts[3]),
                    Completed = parts[4] == "1",
                    CompletedAt = string.IsNullOrWhiteSpace(parts.ElementAtOrDefault(5)) ? null : DateTime.Parse(parts[5])
                };
                 _tasks.Add(item);
            }
        }
    }

     public class TaskProcessor
    {
        private readonly TaskRepository _repo;
        private readonly System.Timers.Timer _timer;
        private bool _running = true;

        public TaskProcessor(TaskRepository repo)
        {
            _repo = repo;

            _timer = new System.Timers.Timer(5000);
            _timer.Elapsed += (s, e) =>
            {
                _repo.Save();
                Console.WriteLine("[Autosave] Sparade uppgifter " + DateTime.Now.ToLongTimeString());
            };
            _timer.AutoReset = true;
            _timer.Enabled = true;

            new Thread(() =>
            {
                while (_running)
                {
                    try
                    {
                        var tasks = _repo.GetAllTasks();

                        foreach (var t in tasks)
                        {
                            if (!t.Completed && t.Priority > 5)
                            {
                                if (new Random().Next(0, 5) == 0) 
                                {
                                    var index = -1;
                                    for (int i = 0; i < tasks.Count; i++)
                                    {
                                        if (tasks[i] == t)
                                        {
                                            index = i + 1; 
                                            break;
                                        }
                                    }
                                    if (index != -1)
                                    {
                                        _repo.CompleteByIndex(index);
                                    }
                                }
                            }
                        }

                        Thread.Sleep(2000);
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("[Bakgrundsfel] " + ex.Message);
                    }
                }
            })
            { IsBackground = true }.Start();
        }

        public double ComputeAverageCompletionSeconds()
        {
            var completed = _repo.GetAllTasks().Where(t => t.Completed && t.CompletedAt.HasValue).ToList();
            if (completed.Count == 0) return 0;

            long totalSeconds = 0;
            foreach (var t in completed)
            {
                var diff = (t.CompletedAt.Value - t.DueDate).TotalSeconds;
                totalSeconds += (long)diff;
            }

            return totalSeconds / completed.Count;
        }

        public void Stop()
        {
            _running = false;
            _timer.Enabled = false;
        }
    }

    public static class Program
    {
        private static TaskRepository _repo = new TaskRepository();
        private static TaskProcessor _processor = new TaskProcessor(_repo);

        public static void Main(string[] args)
        {
            Console.WriteLine("=== BuggyTaskManager ===");
            Console.WriteLine("Avsiktligt buggigt för övning i felrapportering.\n");

            bool exit = false;
            while (!exit)
            {
                PrintMenu();
                Console.Write("Val: ");
                var input = Console.ReadLine();

                switch (input)
                {
                    case "1":
                        AddTaskFlow();
                        break;
                    case "2":
                        ListTasksFlow();
                        break;
                    case "3":
                        CompleteTaskFlow();
                        break;
                    case "4":
                        StatsFlow();
                        break;
                    case "5":
                        ImportFromFileFlow();
                        break;
                    case "0":
                        exit = true;
                        break;
                    default:
                        Console.WriteLine("Okänt val.");
                        break;
                }
            }

            _processor.Stop();
            Console.WriteLine("Hejdå!");
        }

        private static void PrintMenu()
        {
            Console.WriteLine("\nMeny:");
            Console.WriteLine("1. Add Task");
            Console.WriteLine("2. List Tasks");
            Console.WriteLine("3. Complete Task");
            Console.WriteLine("4. Stats");
            Console.WriteLine("5. Import from CSV (data/tasks.csv)");
            Console.WriteLine("0. Exit");
        }

        private static void AddTaskFlow()
        {
            Console.Write("Titel: ");
            var title = Console.ReadLine();

            Console.Write("Prioritet (1-10): ");
            var prStr = Console.ReadLine();
            var prio = int.Parse(prStr ?? "1"); 

            Console.Write("Due date (t.ex. 2025-12-31): ");
            var dueStr = Console.ReadLine();
            var due = DateTime.Parse(dueStr ?? DateTime.Now.ToString()); 

            var item = new TaskItem
            {
                Title = title?.Trim(),
                Priority = prio,
                DueDate = due,
                Completed = false
            };

            _repo.Add(item);
            Console.WriteLine("Uppgift skapad.");
        }

        private static void ListTasksFlow()
        {
            var tasks = _repo.GetAllTasks();
            if (tasks.Count == 0)
            {
                Console.WriteLine("Inga uppgifter.");
                return;
            }

            Console.WriteLine("Uppgifter:");
            for (int i = 0; i < tasks.Count; i++)
            {
                Console.WriteLine($"{i + 1}. {tasks[i]}");
            }
        }

        private static void CompleteTaskFlow()
        {
            Console.Write("Ange index att markera som klar: ");
            var idxStr = Console.ReadLine();
            var idx = int.Parse(idxStr ?? "1"); 

            _repo.CompleteByIndex(idx); 
            Console.WriteLine("Försökte markera som klar.");
        }

        private static void StatsFlow()
        {
            var avg = _processor.ComputeAverageCompletionSeconds(); 
            Console.WriteLine($"Genomsnittlig (felaktigt beräknad) completion-sekunder: {avg}");
        }

        private static void ImportFromFileFlow()
        {
            Console.WriteLine("Importerar från data/tasks.csv …");
            _repo.Load(); 
            Console.WriteLine("Import klar.");
        }
    }
}
