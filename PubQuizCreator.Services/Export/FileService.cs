using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using PubQuizCreator.Core;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Content;
using Drawing = DocumentFormat.OpenXml.Drawing;

namespace PubQuizCreator.Services.Export
{
    public class FileService(MediaService mediaService, SettingsService settingsService, ToastService toastService)
    {
        #region Public Methods

        public async Task<byte[]> ExportAsync(Round round, string templatePath, CancellationToken ct)
        {
            var templateBytes = await File.ReadAllBytesAsync(
                path: templatePath,
                cancellationToken: ct);

            using var stream = new MemoryStream();

            await stream.WriteAsync(
                buffer: templateBytes.AsMemory(0, templateBytes.Length),
                cancellationToken: ct);

            stream.Position = 0;

            var isTemplate = false;

            // 1. Wrap PresentationDocument in an explicit using block to flush all XML parts
            // and relationships into the memory stream upon closing.
            using (var doc = PresentationDocument.Open(
                stream: stream,
                isEditable: true))
            {
                var presentationPart = doc.PresentationPart
                    ?? throw new InvalidOperationException("PresentationPart is null.");

                isTemplate = presentationPart.ContentType.Contains(
                    value: "template.main",
                    comparisonType: StringComparison.OrdinalIgnoreCase);

                var slideParts = GetOrderedSlideParts(presentationPart);
                var templateMap = MapTemplateSlides(slideParts);

                var questionTemplate = templateMap.GetValueOrDefault(Constants.TemplateSlideQuestion);
                var mediaTemplate = templateMap.GetValueOrDefault(Constants.TemplateSlideMedia);
                var answerTemplate = templateMap.GetValueOrDefault(Constants.TemplateSlideAnswer);

                var titleFormat = settingsService.GetFormatTitle();
                var slideIndex = 0;
                var newSlides = new List<SlidePart>();

                // Only slots with a question are exported, so the "next" slot is always the next exported question
                var slots = round.Slots
                    .Where(s => s.Question != null)
                    .OrderBy(s => s.Position).ToArray();

                for (var i = 0; i < slots.Length; i++)
                {
                    var slot = slots[i];
                    var question = slot.Question!;
                    var nextSlot = i + 1 < slots.Length ? slots[i + 1] : null;

                    // Videos cannot be embedded into the slide, so they are skipped with a hint
                    var hasMedia = !string.IsNullOrWhiteSpace(question.MediaFile)
                        && question.MediaType is MediaType.Image or MediaType.Audio;

                    if (!string.IsNullOrWhiteSpace(question.MediaFile)
                        && question.MediaType == MediaType.Video)
                    {
                        toastService.ShowError(
                            $"Video is not supported in the PowerPoint export and was skipped: {question.MediaFile}");
                    }

                    var sourceTemplate = (hasMedia ? mediaTemplate : default)
                        ?? questionTemplate
                        ?? answerTemplate;

                    if (sourceTemplate == null) continue;

                    var clonedSlide = GetSlidePart(
                        document: doc,
                        presentationPart: presentationPart,
                        sourceSlide: sourceTemplate);

                    slideIndex++;

                    UpdateSlideIdentifier(
                        slidePart: clonedSlide,
                        slideName: $"Slide{slideIndex}");

                    var title = GetTitle(
                        titleFormat: titleFormat,
                        position: slot.Position.ToString());

                    var description = GetDescription(
                        questionText: question.Text,
                        description: question.Description);

                    var nextTitle = nextSlot != null
                        ? GetTitle(
                            titleFormat: titleFormat,
                            position: nextSlot.Position.ToString())
                        : null;

                    var notes = GetSpeakerNotes(
                        description: description,
                        nextTitle: nextTitle,
                        nextQuestionText: nextSlot?.Question?.Text);

                    SetShapeText(
                        slidePart: clonedSlide,
                        shapeName: Constants.TemplateShapeTitle,
                        text: title);

                    SetShapeText(
                        slidePart: clonedSlide,
                        shapeName: Constants.TemplateShapeQuestion,
                        text: question.Text);

                    SetShapeText(
                        slidePart: clonedSlide,
                        shapeName: Constants.TemplateShapeQuestionDescription,
                        text: description);

                    SetShapeText(
                        slidePart: clonedSlide,
                        shapeName: Constants.TemplateShapeAnswer,
                        text: question.Answer);

                    SetSpeakerNotes(
                        presentationPart: presentationPart,
                        slidePart: clonedSlide,
                        text: notes);

                    if (hasMedia)
                    {
                        await TryAttachMediaAsync(
                            slidePart: clonedSlide,
                            mediaFileName: question.MediaFile!,
                            mediaType: question.MediaType,
                            ct: ct);
                    }

                    // Flush DOM changes of the cloned slide into its part stream
                    clonedSlide.Slide?.Save();

                    newSlides.Add(clonedSlide);
                }

                RebuildSlideOrder(
                    presentationPart: presentationPart,
                    originalOrder: slideParts,
                    templateMap: templateMap,
                    questionSlides: newSlides);

                presentationPart.Presentation?.Save();
            }

            // 2. Convert POTX to PPTX only after 'doc' has been closed and fully flushed
            var result = stream.ToArray();

            return isTemplate
                ? ConvertPotxToPptx(result)
                : result;
        }

        #endregion Public Methods

        #region Private Methods

        private static byte[] ConvertPotxToPptx(byte[] potxBytes)
        {
            using var input = new MemoryStream(potxBytes);
            using var output = new MemoryStream();

            using (var zipIn = new ZipArchive(
                stream: input,
                mode: ZipArchiveMode.Read))
            {
                // zipOut MUST be disposed before output.ToArray(),
                // as ZipArchive writes the central directory record upon disposal.
                using var zipOut = new ZipArchive(
                    stream: output,
                    mode: ZipArchiveMode.Create,
                    leaveOpen: true);

                foreach (var entry in zipIn.Entries)
                {
                    var newEntry = zipOut.CreateEntry(
                        entryName: entry.FullName,
                        compressionLevel: CompressionLevel.Optimal);

                    using var reader = entry.Open();
                    using var writer = newEntry.Open();

                    if (entry.FullName == "[Content_Types].xml")
                    {
                        using var sr = new StreamReader(reader, Encoding.UTF8);
                        var content = sr.ReadToEnd().Replace(
                            oldValue: "presentationml.template.main+xml",
                            newValue: "presentationml.presentation.main+xml");

                        using var sw = new StreamWriter(writer, new UTF8Encoding(false));
                        sw.Write(content);
                    }
                    else
                    {
                        reader.CopyTo(writer);
                    }
                }

                // zipOut is closed here -> Central directory record is written to 'output'
            }

            return output.ToArray();
        }

        private static NotesSlidePart CreateNotesSlidePart(PresentationPart presentationPart, SlidePart slidePart)
        {
            var notesPart = slidePart.AddNewPart<NotesSlidePart>();

            // 1. Link to the NotesMasterPart
            if (presentationPart.NotesMasterPart is { } notesMasterPart)
            {
                notesPart.AddPart(notesMasterPart);
            }

            // 2. IMPORTANT: Bidirectional link back to the SlidePart!
            // Without this relationship, PowerPoint considers the slide notes corrupted.
            notesPart.AddPart(slidePart);

            notesPart.NotesSlide = new NotesSlide(
                new CommonSlideData(
                    new ShapeTree(
                        new NonVisualGroupShapeProperties(
                            new NonVisualDrawingProperties { Id = 1U, Name = "" },
                            new NonVisualGroupShapeDrawingProperties(),
                            new ApplicationNonVisualDrawingProperties()),
                        new GroupShapeProperties(
                            new Drawing.TransformGroup(
                                new Drawing.Offset { X = 0, Y = 0 },
                                new Drawing.Extents { Cx = 0, Cy = 0 },
                                new Drawing.ChildOffset { X = 0, Y = 0 },
                                new Drawing.ChildExtents { Cx = 0, Cy = 0 })),
                        new Shape(
                            new NonVisualShapeProperties(
                                new NonVisualDrawingProperties { Id = 2U, Name = "Slide Image" },
                                new NonVisualShapeDrawingProperties(
                                    new Drawing.ShapeLocks { NoGrouping = true, NoRotation = true, NoChangeAspect = true }),
                                new ApplicationNonVisualDrawingProperties(
                                    new PlaceholderShape { Type = PlaceholderValues.SlideImage })),
                            new ShapeProperties()),
                        new Shape(
                            new NonVisualShapeProperties(
                                new NonVisualDrawingProperties { Id = 3U, Name = "Notes Placeholder" },
                                new NonVisualShapeDrawingProperties(
                                    new Drawing.ShapeLocks { NoGrouping = true }),
                                new ApplicationNonVisualDrawingProperties(
                                    new PlaceholderShape { Type = PlaceholderValues.Body, Index = 1U })),
                            new ShapeProperties(),
                            new TextBody(
                                new Drawing.BodyProperties(),
                                new Drawing.ListStyle())))),
                new ColorMapOverride(new Drawing.MasterColorMapping()));

            notesPart.NotesSlide.Save();
            return notesPart;
        }

        private static Shape? FindShapeByName(Slide slide, string name)
        {
            return slide.Descendants<Shape>()
                .FirstOrDefault(sp => sp.NonVisualShapeProperties?
                    .NonVisualDrawingProperties?.Name?.Value == name);
        }

        private static string GetDescription(string? questionText, string? description)
        {
            var builder = new StringBuilder();

            if (!string.IsNullOrWhiteSpace(questionText))
            {
                builder.AppendLine(questionText);
            }

            if (!string.IsNullOrWhiteSpace(description))
            {
                builder.AppendLine(description);
            }

            return builder.ToString();
        }

        private static string GetImageContentType(string fileName)
        {
            var ext = Path.GetExtension(fileName).ToLowerInvariant();

            return ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                ".webp" => "image/webp",
                ".svg" => "image/svg+xml",
                _ => "image/png"
            };
        }

        private static List<SlidePart> GetOrderedSlideParts(PresentationPart presentationPart)
        {
            var slideIdList = presentationPart.Presentation?.SlideIdList
                ?? throw new InvalidOperationException("SlideIdList is null.");

            return slideIdList.Elements<SlideId>()
                .Select(sid => (SlidePart)presentationPart.GetPartById(sid.RelationshipId!)).ToList();
        }

        private static SlidePart GetSlidePart(PresentationDocument document, PresentationPart presentationPart,
            SlidePart sourceSlide)
        {
            var newSlidePart = presentationPart.AddNewPart<SlidePart>();

            // 1. Explicitly attach the SlideLayoutPart using the exact original relationship ID
            if (sourceSlide.SlideLayoutPart is { } layoutPart)
            {
                var layoutRelId = sourceSlide.GetIdOfPart(layoutPart);
                newSlidePart.AddPart(layoutPart, layoutRelId);
            }

            // 2. Clone the slide XML content
            using (var sourceStream = sourceSlide.GetStream(FileMode.Open))
            using (var targetStream = newSlidePart.GetStream(FileMode.Create))
            {
                sourceStream.CopyTo(targetStream);
            }

            // 3. Copy standard parts (Images, Embedded parts, etc.) with exact original ID
            foreach (var rel in sourceSlide.Parts)
            {
                if (rel.OpenXmlPart is SlideLayoutPart or NotesSlidePart)
                    continue;

                if (rel.OpenXmlPart is ImagePart imagePart)
                {
                    var newImagePart = newSlidePart.AddImagePart(
                        contentType: imagePart.ContentType,
                        id: rel.RelationshipId);

                    using var imgStream = imagePart.GetStream(FileMode.Open);
                    newImagePart.FeedData(imgStream);
                }
                else
                {
                    newSlidePart.AddPart(
                        part: rel.OpenXmlPart,
                        id: rel.RelationshipId);
                }
            }

            // 4. Copy external relationships
            foreach (var extRel in sourceSlide.ExternalRelationships)
            {
                newSlidePart.AddExternalRelationship(
                    relationshipType: extRel.RelationshipType,
                    externalUri: extRel.Uri,
                    id: extRel.Id);
            }

            // 5. Copy hyperlink relationships
            foreach (var hypRel in sourceSlide.HyperlinkRelationships)
            {
                newSlidePart.AddHyperlinkRelationship(
                    hyperlinkUri: hypRel.Uri,
                    isExternal: hypRel.IsExternal,
                    id: hypRel.Id);
            }

            // 6. Give every cloned slide its own copy of the media data parts. A shared part would let the
            // audio replacement of one slide overwrite the audio of all other slides.
            // The audio and media relationships of a slide point to the same source part and share one copy.
            var mediaCopies = new Dictionary<MediaDataPart, MediaDataPart>();

            foreach (var dpRef in sourceSlide.DataPartReferenceRelationships)
            {
                if (dpRef.DataPart is not MediaDataPart sourcePart) continue;

                if (!mediaCopies.TryGetValue(sourcePart, out var mediaDataPart))
                {
                    mediaDataPart = document.CreateMediaDataPart(
                        contentType: sourcePart.ContentType,
                        extension: Path.GetExtension(sourcePart.Uri.OriginalString));

                    using (var partStream = sourcePart.GetStream())
                    {
                        mediaDataPart.FeedData(partStream);
                    }

                    mediaCopies[sourcePart] = mediaDataPart;
                }

                switch (dpRef)
                {
                    case AudioReferenceRelationship audioRef:
                        newSlidePart.AddAudioReferenceRelationship(
                            mediaDataPart: mediaDataPart,
                            id: audioRef.Id);
                        break;

                    case MediaReferenceRelationship mediaRef:
                        newSlidePart.AddMediaReferenceRelationship(
                            mediaDataPart: mediaDataPart,
                            id: mediaRef.Id);
                        break;

                    case VideoReferenceRelationship videoRef:
                        newSlidePart.AddVideoReferenceRelationship(
                            mediaDataPart: mediaDataPart,
                            id: videoRef.Id);
                        break;
                }
            }

            return newSlidePart;
        }

        private static string GetSpeakerNotes(string description, string? nextTitle, string? nextQuestionText)
        {
            var builder = new StringBuilder(description.TrimEnd());

            // Preview of the next question only, the answer is intentionally omitted
            if (!string.IsNullOrWhiteSpace(nextQuestionText))
            {
                if (builder.Length > 0)
                {
                    builder.AppendLine();
                    builder.AppendLine();
                }

                builder.AppendLine(string.IsNullOrWhiteSpace(nextTitle)
                    ? "Next question:"
                    : $"Next: {nextTitle}");

                builder.AppendLine(nextQuestionText);
            }

            return builder.ToString();
        }

        private static string GetTitle(string titleFormat, string position)
        {
            return titleFormat.Replace(
                oldValue: "{position}",
                newValue: position);
        }

        private static Dictionary<string, SlidePart> MapTemplateSlides(List<SlidePart> slideParts)
        {
            var result = new Dictionary<string, SlidePart>(StringComparer.OrdinalIgnoreCase);

            foreach (var sp in slideParts)
            {
                var name = sp.Slide?.CommonSlideData?.Name?.Value;
                if (!string.IsNullOrEmpty(name))
                {
                    result[name] = sp;
                }
            }

            return result;
        }

        private static void RebuildSlideOrder(PresentationPart presentationPart, List<SlidePart> originalOrder,
            Dictionary<string, SlidePart> templateMap, List<SlidePart> questionSlides)
        {
            var presentation = presentationPart.Presentation;
            var slideIdList = presentation?.SlideIdList
                ?? throw new InvalidOperationException("SlideIdList is null.");

            var templateSlideNames = new[]
            {
                Constants.TemplateSlideQuestion,
                Constants.TemplateSlideMedia,
                Constants.TemplateSlideAnswer
            };

            var slidesToRemove = templateSlideNames
                .Select(name => templateMap.GetValueOrDefault(name))
                .OfType<SlidePart>().ToHashSet();

            var templateIndices = originalOrder
                .Select((sp, i) => (SlidePart: sp, Index: i))
                .Where(x => slidesToRemove.Contains(x.SlidePart))
                .Select(x => x.Index).ToArray();

            var insertAt = templateIndices.Length > 0
                ? templateIndices.Min()
                : originalOrder.Count;

            var removeThrough = templateIndices.Length > 0
                ? templateIndices.Max()
                : insertAt - 1;

            var desiredOrder = originalOrder
                .Take(insertAt)
                .Concat(questionSlides)
                .Concat(originalOrder.Skip(removeThrough + 1)).ToArray();

            foreach (var slideToRemove in slidesToRemove)
            {
                if (slideToRemove.NotesSlidePart is { } notesPart)
                {
                    slideToRemove.DeletePart(notesPart);
                }

                presentationPart.DeletePart(slideToRemove);
            }

            slideIdList.RemoveAllChildren<SlideId>();

            uint nextId = 256;
            foreach (var slidePart in desiredOrder)
            {
                slideIdList.Append(new SlideId
                {
                    Id = nextId++,
                    RelationshipId = presentationPart.GetIdOfPart(slidePart)
                });
            }

            presentation.Save();
        }

        private static void ReplaceMediaAudio(SlidePart slidePart, byte[] audioBytes)
        {
            var slide = slidePart.Slide;
            if (slide == null) return;

            // 1. Locate only the placeholder picture shape designated for media
            var mediaPic = slide.Descendants<Picture>()
                .FirstOrDefault(pic => pic.NonVisualPictureProperties?
                    .NonVisualDrawingProperties?.Name?.Value == Constants.TemplateShapeMedia);

            if (mediaPic == null) return;

            // 2. Resolve the relationship ID pointing to the target audio data part
            var appNonVisualProps = mediaPic.NonVisualPictureProperties?
                .ApplicationNonVisualDrawingProperties;

            var audioRelId = appNonVisualProps?
                .GetFirstChild<Drawing.AudioFromFile>()?.Link?.Value;

            // Check PowerPoint 2010+ media extension if AudioFromFile is not present
            if (string.IsNullOrEmpty(audioRelId))
            {
                var mediaElement = appNonVisualProps?
                    .Descendants<DocumentFormat.OpenXml.Office2010.PowerPoint.Media>()
                    .FirstOrDefault();

                audioRelId = mediaElement?.Embed?.Value;
            }

            if (string.IsNullOrEmpty(audioRelId)) return;

            // 3. Find the matching relationship and update only its data stream
            var targetRel = slidePart.DataPartReferenceRelationships
                .FirstOrDefault(rel => rel.Id == audioRelId);

            if (targetRel?.DataPart is MediaDataPart targetMediaPart)
            {
                using var ms = new MemoryStream(audioBytes);
                targetMediaPart.FeedData(ms);
            }
            else if (slidePart.TryGetPartById(audioRelId, out var directPart))
            {
                // Fallback for presentations embedding audio via direct Part reference
                using var ms = new MemoryStream(audioBytes);
                using var stream = directPart.GetStream(FileMode.Create);
                ms.CopyTo(stream);
            }
        }

        private static void ReplaceMediaImage(SlidePart slidePart, byte[] imageBytes, string fileName)
        {
            var slide = slidePart.Slide;

            var mediaPic = slide?.Descendants<Picture>()
                .FirstOrDefault(pic => pic.NonVisualPictureProperties?
                    .NonVisualDrawingProperties?.Name?.Value == Constants.TemplateShapeMedia);

            if (mediaPic?.BlipFill?.Blip is not { Embed.Value: { } relId } blip)
                return;

            if (slidePart.TryGetPartById(
                id: relId,
                part: out var part)
                && part is ImagePart existingImage)
            {
                using var ms = new MemoryStream(imageBytes);
                existingImage.FeedData(ms);
            }
            else
            {
                var contentType = GetImageContentType(fileName);
                var newImagePart = slidePart.AddImagePart(contentType);

                using var ms = new MemoryStream(imageBytes);
                newImagePart.FeedData(ms);

                blip.Embed = slidePart.GetIdOfPart(newImagePart);
            }
        }

        private static void SetShapeText(SlidePart slidePart, string shapeName, string? text)
        {
            if (slidePart.Slide == null || string.IsNullOrEmpty(text))
                return;

            var shape = FindShapeByName(slide: slidePart.Slide, name: shapeName);
            var txBody = shape?.TextBody;
            if (txBody == null) return;

            var firstPara = txBody.Elements<Drawing.Paragraph>().FirstOrDefault();
            var firstRun = firstPara?.Elements<Drawing.Run>().FirstOrDefault();

            txBody.RemoveAllChildren<Drawing.Paragraph>();

            var newPara = new Drawing.Paragraph();
            if (firstPara?.ParagraphProperties?.CloneNode(true) is Drawing.ParagraphProperties paraProps)
            {
                newPara.Append(paraProps);
            }

            var newRun = new Drawing.Run();
            if (firstRun?.RunProperties?.CloneNode(true) is Drawing.RunProperties runProps)
            {
                runProps.Dirty = null;
                runProps.SpellingError = null;
                newRun.Append(runProps);
            }

            newRun.Append(new Drawing.Text(text));
            newPara.Append(newRun);
            txBody.Append(newPara);
        }

        private static void SetSpeakerNotes(PresentationPart presentationPart, SlidePart slidePart, string text)
        {
            var notesPart = slidePart.NotesSlidePart ?? CreateNotesSlidePart(presentationPart, slidePart);

            var notesBody = notesPart.NotesSlide?
                .Descendants<Shape>()
                .FirstOrDefault(s => s.NonVisualShapeProperties?
                    .ApplicationNonVisualDrawingProperties?
                    .GetFirstChild<PlaceholderShape>()?.Type?.Value == PlaceholderValues.Body);

            if (notesBody?.TextBody is not { } txBody) return;

            txBody.RemoveAllChildren<Drawing.Paragraph>();

            // One paragraph per line, since line breaks inside a:t are not rendered by PowerPoint
            var lines = text
                .TrimEnd()
                .Replace("\r\n", "\n")
                .Split('\n');

            foreach (var line in lines)
            {
                var paragraph = new Drawing.Paragraph();

                if (line.Length > 0)
                {
                    paragraph.Append(new Drawing.Run(
                        new Drawing.RunProperties { Language = "en-US" },
                        new Drawing.Text(line)));
                }
                else
                {
                    // Empty paragraph needs end properties to keep its line height
                    paragraph.Append(new Drawing.EndParagraphRunProperties { Language = "en-US" });
                }

                txBody.Append(paragraph);
            }

            notesPart.NotesSlide?.Save();
        }

        private static void UpdateSlideIdentifier(SlidePart slidePart, string slideName)
        {
            var commonData = slidePart.Slide?.CommonSlideData;
            if (commonData != null)
            {
                commonData.Name = slideName;
            }
        }

        private async Task TryAttachMediaAsync(SlidePart slidePart, string mediaFileName, MediaType mediaType,
            CancellationToken ct)
        {
            try
            {
                var mediaBytes = await mediaService.LoadAsync(
                    fileName: mediaFileName,
                    ct: ct);

                if (mediaType == MediaType.Audio)
                {
                    ReplaceMediaAudio(
                        slidePart: slidePart,
                        audioBytes: mediaBytes);
                }
                else
                {
                    ReplaceMediaImage(
                        slidePart: slidePart,
                        imageBytes: mediaBytes,
                        fileName: mediaFileName);
                }
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                toastService.ShowError($"Media file not found: {mediaFileName}");
            }
        }

        #endregion Private Methods
    }
}
