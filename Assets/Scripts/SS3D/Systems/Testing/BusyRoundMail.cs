using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// How the busy round's processes talk (Testing/performance/busy_round.py): files in the run's folder, all on one machine,
    /// so the game's own network stays as it is. A client asks the server for something ("busyMain.7.ask") and waits for the
    /// answer ("busyMain.7.reply"); the watched client orders the rest of the crowd about ("order").
    /// </summary>
    public sealed class BusyRoundMail
    {
        private const string Ask = ".ask";
        private const string Reply = ".reply";
        private readonly string _folder;
        private readonly string _name;
        private int _asked;
        private string _order = string.Empty;

        /// <param name="folder">The run's folder.</param>
        /// <param name="name">Who asks: the client's ckey, by which the server finds its body.</param>
        public BusyRoundMail(string folder, string name)
        {
            _folder = Path.Combine(folder, "mail");
            _name = name;
            Directory.CreateDirectory(_folder);
        }

        /// <summary>The watched client is done, and everyone may stop.</summary>
        public bool Finished => File.Exists(Path.Combine(_folder, "finished"));

        public void Finish() => Write("finished", string.Empty);

        /// <summary>What the crowd is to do from now on.</summary>
        public void Order(string what) => Write("order", what);

        public string CurrentOrder()
        {
            string path = Path.Combine(_folder, "order");
            try
            {
                if (File.Exists(path))
                    _order = File.ReadAllText(path);
            }
            catch (IOException)
            {
                // Being written over: the one before holds for another frame.
            }

            return _order;
        }

        public IEnumerator Request(string request, float timeoutSeconds, Action<string> onReply = null)
        {
            string stem = $"{_name}.{(++_asked).ToString(CultureInfo.InvariantCulture)}";
            Write(stem + Ask, request);
            string reply = Path.Combine(_folder, stem + Reply);
            float start = Time.realtimeSinceStartup;
            while (!File.Exists(reply))
            {
                if (Time.realtimeSinceStartup - start > timeoutSeconds)
                    throw new TimeoutException($"The server never answered '{request}'");
                yield return null;
            }

            string text = File.ReadAllText(reply);
            File.Delete(reply);
            onReply?.Invoke(text);
        }

        /// <summary>Server: the requests waiting, each with who asks; <see cref="Answer"/> each.</summary>
        public List<(string Stem, string Name, string Request)> Waiting() =>
            Directory.EnumerateFiles(_folder, "*" + Ask)
                .Select(path => (Path.GetFileNameWithoutExtension(path), Path.GetFileName(path).Split('.')[0], File.ReadAllText(path)))
                .ToList();

        public void Answer(string stem, string reply)
        {
            File.Delete(Path.Combine(_folder, stem + Ask));
            Write(stem + Reply, reply);
        }

        /// <summary>Whole or not there at all, for the process waiting on it.</summary>
        private void Write(string file, string text)
        {
            string path = Path.Combine(_folder, file);
            string part = $"{path}.{_name}.part";
            File.WriteAllText(part, text);
            File.Delete(path);
            File.Move(part, path);
        }
    }
}
