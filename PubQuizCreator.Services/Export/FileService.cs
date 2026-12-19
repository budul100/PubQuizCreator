using System.IO.Compression;
using System.Text;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Presentation;
using PubQuizCreator.Core.Models;
using PubQuizCreator.Core.Types;
using PubQuizCreator.Services.App;
using PubQuizCreator.Services.Content;
using PubQuizCreator.Services.Helpers;
using Drawing = DocumentFormat.OpenXml.Drawing;

namespace PubQuizCreator.Services.Export;

public class FileService(MediaService mediaService, SettingsService settingsService, ExportNotifier exportNotifier)
{
    #region Private Fields

    // Size of the invisible audio shape in EMU (about 0.33 inch)
    private const int AudioIconSize = 304800;

    // 1x1 transparent PNG
    private const string IconBase64 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGNgYGBgAAAABQABpfZFQAAAAABJRU5ErkJggg==";

    // Video types PowerPoint plays reliably
    private static readonly HashSet<string> videoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".m4v", ".mov", ".mp4"
    };

    #endregion Private Fields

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

            var names = settingsService.GetPlaceholders();
            var slideParts = GetOrderedSlideParts(presentationPart);
            var templateMap = MapTemplateSlides(slideParts);

            var questionTemplate = templateMap.GetValueOrDefault(names.SlideQuestion);
            var audioTemplate = templateMap.GetValueOrDefault(names.SlideAudio);
            var imageTemplate = templateMap.GetValueOrDefault(names.SlideImage);
            var videoTemplate = templateMap.GetValueOrDefault(names.SlideVideo);
            var answerTemplate = templateMap.GetValueOrDefault(names.SlideAnswer);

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

                var hasFile = !string.IsNullOrWhiteSpace(question.MediaFile);

                // Audio, images and videos have their own template slides, the question slide is the fallback
                var hasImage = hasFile && question.MediaType == MediaType.Image;
                var hasAudio = hasFile && question.MediaType == MediaType.Audio;
                var hasVideo = hasFile && question.MediaType == MediaType.Video;

                // Only types PowerPoint plays reliably are embedded, the others are skipped with a hint
                if (hasVideo && !videoExtensions.Contains(Path.GetExtension(question.MediaFile!)))
                {
                    exportNotifier.Warn(
                        $"Video type is not supported in the PowerPoint export (use .mp4 or .mov) and was skipped: {question.MediaFile}");

                    hasVideo = false;
                }

                var preferredTemplate = hasAudio
                    ? audioTemplate
                    : hasVideo
                        ? videoTemplate ?? imageTemplate
                        : hasImage
                            ? imageTemplate
                            : null;

                var sourceTemplate = preferredTemplate
                    ?? questionTemplate
                    ?? answerTemplate;

                if (sourceTemplate == null)
                {
                    continue;
                }

                var clonedSlide = GetSlidePart(
                    document: doc,
                    presentationPart: presentationPart,
                    sourceSlide: sourceTemplate);

                slideIndex++;

                UpdateSlideIdentifier(
                    slidePart: clonedSlide,
                    slideName: $"Slide{slideIndex}");

                // Template slides are usually hidden, the exported slides must show up in the presentation
                clonedSlide.Slide?.Show = null;

                var title = GetTitle(
                    titleFormat: titleFormat,
                    position: slot.Position.ToString());

                // Quotes are converted for the slides only, the stored texts stay as entered
                var questionText = Typography.ToGermanQuotes(question.Text);
                var answer = Typography.ToGermanQuotes(question.Answer);
                var answerDescription = Typography.ToGermanQuotes(question.AnswerDescription);

                var description = GetDescription(
                    questionText: questionText,
                    description: Typography.ToGermanQuotes(question.Description));

                var nextTitle = nextSlot != null
                    ? GetTitle(
                        titleFormat: titleFormat,
                        position: nextSlot.Position.ToString())
                    : null;

                var notes = GetSpeakerNotes(
                    description: description,
                    answerDescription: answerDescription,
                    nextTitle: nextTitle,
                    nextQuestionText: Typography.ToGermanQuotes(nextSlot?.Question?.Text));

                SetShapeText(
                    slidePart: clonedSlide,
                    shapeName: names.ShapeTitle,
                    text: title);

                SetShapeText(
                    slidePart: clonedSlide,
                    shapeName: names.ShapeQuestion,
                    text: questionText);

                SetShapeText(
                    slidePart: clonedSlide,
                    shapeName: names.ShapeQuestionDescription,
                    text: description);

                SetShapeText(
                    slidePart: clonedSlide,
                    shapeName: names.ShapeAnswer,
                    text: answer);

                // Cleared if there is no note, so the placeholder text of the template never shows up
                SetShapeText(
                    slidePart: clonedSlide,
                    shapeName: names.ShapeAnswerDescription,
                    text: answerDescription,
                    clearIfEmpty: true);

                SetSpeakerNotes(
                    presentationPart: presentationPart,
                    slidePart: clonedSlide,
                    text: notes);

                // Unused media shapes go together with their animation, otherwise the template content would show or play
                if (!hasAudio)
                {
                    RemoveShape(
                        slidePart: clonedSlide,
                        shapeName: names.ShapeAudio);
                }

                if (!hasVideo)
                {
                    RemoveShape(
                        slidePart: clonedSlide,
                        shapeName: names.ShapeVideo);
                }

                if (!hasImage)
                {
                    RemoveShape(
                        slidePart: clonedSlide,
                        shapeName: names.ShapeImage);
                }

                if (hasImage || hasAudio || hasVideo)
                {
                    await TryAttachMediaAsync(
                        document: doc,
                        slidePart: clonedSlide,
                        mediaFileName: question.MediaFile!,
                        mediaType: question.MediaType,
                        imageShape: names.ShapeImage,
                        audioShape: names.ShapeAudio,
                        videoShape: names.ShapeVideo,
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
                questionSlides: newSlides,
                names: names);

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

    private static Picture? FindPictureByName(Slide slide, string name)
    {
        return slide.Descendants<Picture>()
            .FirstOrDefault(pic => pic.NonVisualPictureProperties?
                .NonVisualDrawingProperties?.Name?.Value == name);
    }

    private static Shape? FindShapeByName(Slide slide, string name)
    {
        return slide.Descendants<Shape>()
            .FirstOrDefault(sp => sp.NonVisualShapeProperties?
                .NonVisualDrawingProperties?.Name?.Value == name);
    }

    private static string GetAudioContentType(string extension)
    {
        return extension switch
        {
            ".aac" => "audio/aac",
            ".flac" => "audio/flac",
            ".m4a" => "audio/mp4",
            ".mp3" => "audio/mpeg",
            ".ogg" or ".opus" => "audio/ogg",
            ".wav" => "audio/wav",
            _ => "audio/mpeg"
        };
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

    private static (string? FileRelId, string? MediaRelId) GetMediaRelIds(Picture picture)
    {
        var properties = picture.NonVisualPictureProperties?
            .ApplicationNonVisualDrawingProperties;

        // PowerPoint stores audio and video twice: as file link and as media embed (2010+)
        var fileRelId = properties?.GetFirstChild<Drawing.AudioFromFile>()?.Link?.Value
            ?? properties?.GetFirstChild<Drawing.VideoFromFile>()?.Link?.Value;

        var mediaRelId = properties?
            .Descendants<DocumentFormat.OpenXml.Office2010.PowerPoint.Media>()
            .FirstOrDefault()?.Embed?.Value;

        return (
            string.IsNullOrEmpty(fileRelId) ? null : fileRelId,
            string.IsNullOrEmpty(mediaRelId) ? null : mediaRelId);
    }

    private static SlidePart[] GetOrderedSlideParts(PresentationPart presentationPart)
    {
        var slideIdList = presentationPart.Presentation?.SlideIdList
            ?? throw new InvalidOperationException("SlideIdList is null.");

        return slideIdList.Elements<SlideId>()
            .Select(sid => (SlidePart)presentationPart.GetPartById(sid.RelationshipId!)).ToArray();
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
            {
                continue;
            }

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

        // 6. Give every cloned slide its own copy of the media data parts, so slides never share one part.
        // The audio and media relationships of a slide point to the same source part and share one copy.
        var mediaCopies = new Dictionary<MediaDataPart, MediaDataPart>();

        foreach (var dpRef in sourceSlide.DataPartReferenceRelationships)
        {
            if (dpRef.DataPart is not MediaDataPart sourcePart)
            {
                continue;
            }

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

    private static string GetSpeakerNotes(string description, string answerDescription, string? nextTitle,
        string? nextQuestionText)
    {
        var builder = new StringBuilder(description.TrimEnd());

        if (!string.IsNullOrWhiteSpace(answerDescription))
        {
            if (builder.Length > 0)
            {
                builder.AppendLine();
                builder.AppendLine();
            }

            builder.AppendLine("Answer notes:");
            builder.Append(answerDescription.TrimEnd());
        }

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

    private static string GetVideoContentType(string extension)
    {
        return extension switch
        {
            ".mov" => "video/quicktime",
            _ => "video/mp4"
        };
    }

    private static Dictionary<string, SlidePart> MapTemplateSlides(SlidePart[] slideParts)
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

    private static void RebuildSlideOrder(PresentationPart presentationPart, SlidePart[] originalOrder,
        Dictionary<string, SlidePart> templateMap, List<SlidePart> questionSlides, Placeholders names)
    {
        var presentation = presentationPart.Presentation;
        var slideIdList = presentation?.SlideIdList
            ?? throw new InvalidOperationException("SlideIdList is null.");

        var templateSlideNames = new[]
        {
            names.SlideQuestion,
            names.SlideAudio,
            names.SlideImage,
            names.SlideVideo,
            names.SlideAnswer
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
            : originalOrder.Length;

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

    // Removes the entries of a shape from the animation sequence, a dangling shape reference makes PowerPoint repair the file
    private static void RemoveAnimations(Slide slide, uint shapeId)
    {
        var timing = slide.GetFirstChild<Timing>();

        if (timing is null)
        {
            return;
        }

        var targets = timing.Descendants<ShapeTarget>()
            .Where(t => t.ShapeId?.Value == shapeId.ToString()).ToArray();

        foreach (var target in targets)
        {
            // Media node, which sits directly below the root list of the timing
            if (target.Ancestors<Audio>().FirstOrDefault() is { } audio)
            {
                audio.Remove();

                continue;
            }

            var effect = target.Ancestors<ParallelTimeNode>()
                .FirstOrDefault(p => p.CommonTimeNode?.PresetClass?.HasValue == true);

            if (effect?.Parent is null)
            {
                continue;
            }

            var current = effect.Parent;
            effect.Remove();

            // Empty click groups are removed as well, the main sequence itself stays
            while (current is ChildTimeNodeList list
                && !list.HasChildren
                && list.Parent is CommonTimeNode node
                && node.NodeType?.Value != TimeNodeValues.MainSequence
                && node.Parent is ParallelTimeNode owner)
            {
                current = owner.Parent;
                owner.Remove();
            }
        }
    }

    private static void RemoveShape(SlidePart slidePart, string shapeName)
    {
        var slide = slidePart.Slide;
        var picture = slide is null
            ? null
            : FindPictureByName(
                slide: slide,
                name: shapeName);

        if (slide is null || picture is null)
        {
            return;
        }

        var shapeId = picture.NonVisualPictureProperties?.NonVisualDrawingProperties?.Id?.Value;

        if (shapeId.HasValue)
        {
            RemoveAnimations(
                slide: slide,
                shapeId: shapeId.Value);
        }

        var (fileRelId, mediaRelId) = GetMediaRelIds(picture);

        picture.Remove();

        foreach (var relId in new[] { fileRelId, mediaRelId }.OfType<string>().Distinct())
        {
            if (slidePart.DataPartReferenceRelationships.Any(r => r.Id == relId))
            {
                slidePart.DeleteReferenceRelationship(relId);
            }
        }
    }

    // Replaces the file of the audio or video shape of the template and keeps its position in the animation sequence
    private static bool ReplaceMedia(PresentationDocument document, SlidePart slidePart, byte[] bytes,
        string fileName, string shapeName, bool isVideo)
    {
        var slide = slidePart.Slide;
        var picture = slide is null
            ? null
            : FindPictureByName(
                slide: slide,
                name: shapeName);

        if (picture is null)
        {
            return false;
        }

        var (fileRelId, mediaRelId) = GetMediaRelIds(picture);
        var firstRelId = fileRelId ?? mediaRelId;

        if (firstRelId is null)
        {
            return false;
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        var contentType = isVideo
            ? GetVideoContentType(extension)
            : GetAudioContentType(extension);

        var current = slidePart.DataPartReferenceRelationships
            .FirstOrDefault(r => r.Id == firstRelId)?.DataPart;

        using var stream = new MemoryStream(bytes);

        // Same type: the existing part is overwritten
        if (current is MediaDataPart existing
            && existing.ContentType == contentType)
        {
            existing.FeedData(stream);

            return true;
        }

        // Other type: a new part with fitting type and extension takes over the relationship IDs of the template
        var replacement = document.CreateMediaDataPart(
            contentType: contentType,
            extension: extension);

        replacement.FeedData(stream);

        if (fileRelId is not null)
        {
            slidePart.DeleteReferenceRelationship(fileRelId);

            if (isVideo)
            {
                slidePart.AddVideoReferenceRelationship(
                    mediaDataPart: replacement,
                    id: fileRelId);

                var videoFile = picture.NonVisualPictureProperties?
                    .ApplicationNonVisualDrawingProperties?
                    .GetFirstChild<Drawing.VideoFromFile>();

                // The SDK offers no property for the type attribute of the video link
                videoFile?.SetAttribute(new DocumentFormat.OpenXml.OpenXmlAttribute(
                    qualifiedName: "contentType",
                    namespaceUri: string.Empty,
                    value: contentType));
            }
            else
            {
                slidePart.AddAudioReferenceRelationship(
                    mediaDataPart: replacement,
                    id: fileRelId);
            }
        }

        if (mediaRelId is not null)
        {
            slidePart.DeleteReferenceRelationship(mediaRelId);

            slidePart.AddMediaReferenceRelationship(
                mediaDataPart: replacement,
                id: mediaRelId);
        }

        return true;
    }

    private static void ReplaceMediaImage(SlidePart slidePart, byte[] imageBytes, string fileName, string imageShape)
    {
        var slide = slidePart.Slide;

        var mediaPic = slide?.Descendants<Picture>()
            .FirstOrDefault(pic => pic.NonVisualPictureProperties?
                .NonVisualDrawingProperties?.Name?.Value == imageShape);

        if (mediaPic?.BlipFill?.Blip is not { Embed.Value: { } relId } blip)
        {
            return;
        }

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

    private static void SetShapeText(SlidePart slidePart, string shapeName, string? text, bool clearIfEmpty = false)
    {
        if (slidePart.Slide == null || (string.IsNullOrEmpty(text) && !clearIfEmpty))
        {
            return;
        }

        var shape = FindShapeByName(slide: slidePart.Slide, name: shapeName);
        var txBody = shape?.TextBody;
        if (txBody == null)
        {
            return;
        }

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

        newRun.Append(new Drawing.Text(text ?? string.Empty));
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

        if (notesBody?.TextBody is not { } txBody)
        {
            return;
        }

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
        commonData?.Name = slideName;
    }

    // Adds the audio as an invisible shape that starts automatically with the slide and is hidden during the show
    private void AddBackgroundAudio(PresentationDocument document, SlidePart slidePart, byte[] audioBytes,
        string fileName)
    {
        var slide = slidePart.Slide;
        var shapeTree = slide?.CommonSlideData?.ShapeTree;

        if (slide is null || shapeTree is null)
        {
            return;
        }

        var extension = Path.GetExtension(fileName).ToLowerInvariant();

        var audioPart = document.CreateMediaDataPart(
            contentType: GetAudioContentType(extension),
            extension: extension);

        using (var audioStream = new MemoryStream(audioBytes))
        {
            audioPart.FeedData(audioStream);
        }

        // PowerPoint expects the audio link (a:audioFile) and the media embed (p14:media) on the same part
        var audioRelId = slidePart.AddAudioReferenceRelationship(mediaDataPart: audioPart).Id;
        var mediaRelId = slidePart.AddMediaReferenceRelationship(mediaDataPart: audioPart).Id;

        // A transparent pixel serves as the poster frame, so nothing shows up in the editor either
        var iconPart = slidePart.AddImagePart("image/png");

        using (var iconStream = new MemoryStream(Convert.FromBase64String(IconBase64)))
        {
            iconPart.FeedData(iconStream);
        }

        var iconRelId = slidePart.GetIdOfPart(iconPart);

        var shapeId = slide.Descendants<NonVisualDrawingProperties>()
            .Select(p => p.Id?.Value ?? 0U)
            .DefaultIfEmpty(1U)
            .Max() + 1;

        var slideSize = document.PresentationPart?.Presentation?.SlideSize;
        var slideWidth = slideSize?.Cx?.Value ?? 12192000;
        var slideHeight = slideSize?.Cy?.Value ?? 6858000;

        var x = slideWidth - AudioIconSize;
        var y = slideHeight - AudioIconSize;

        shapeTree.Append(new Picture($$"""
            <p:pic xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main" xmlns:a="http://schemas.openxmlformats.org/drawingml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">
              <p:nvPicPr>
                <p:cNvPr id="{{shapeId}}" name="Background audio"><a:hlinkClick r:id="" action="ppaction://media"/></p:cNvPr>
                <p:cNvPicPr><a:picLocks noChangeAspect="1"/></p:cNvPicPr>
                <p:nvPr>
                  <a:audioFile r:link="{{audioRelId}}"/>
                  <p:extLst>
                    <p:ext uri="{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}">
                      <p14:media xmlns:p14="http://schemas.microsoft.com/office/powerpoint/2010/main" r:embed="{{mediaRelId}}"/>
                    </p:ext>
                  </p:extLst>
                </p:nvPr>
              </p:nvPicPr>
              <p:blipFill><a:blip r:embed="{{iconRelId}}"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>
              <p:spPr>
                <a:xfrm><a:off x="{{x}}" y="{{y}}"/><a:ext cx="{{AudioIconSize}}" cy="{{AudioIconSize}}"/></a:xfrm>
                <a:prstGeom prst="rect"><a:avLst/></a:prstGeom>
              </p:spPr>
            </p:pic>
            """));

        if (slide.GetFirstChild<Timing>() is not null)
        {
            exportNotifier.Warn(
                $"The template slide already has animations, so the audio does not start automatically: {fileName}");

            return;
        }

        // Starts with the slide, stops when it ends. "showWhenStopped=0" hides the shape during the show.
        var timing = new Timing($$"""
            <p:timing xmlns:p="http://schemas.openxmlformats.org/presentationml/2006/main">
              <p:tnLst>
                <p:par>
                  <p:cTn id="1" dur="indefinite" restart="never" nodeType="tmRoot">
                    <p:childTnLst>
                      <p:seq concurrent="1" nextAc="seek">
                        <p:cTn id="2" dur="indefinite" nodeType="mainSeq">
                          <p:childTnLst>
                            <p:par>
                              <p:cTn id="3" fill="hold">
                                <p:stCondLst><p:cond delay="indefinite"/><p:cond evt="onBegin" delay="0"><p:tn val="2"/></p:cond></p:stCondLst>
                                <p:childTnLst>
                                  <p:par>
                                    <p:cTn id="4" fill="hold">
                                      <p:stCondLst><p:cond delay="0"/></p:stCondLst>
                                      <p:childTnLst>
                                        <p:par>
                                          <p:cTn id="5" presetID="1" presetClass="mediacall" presetSubtype="0" fill="hold" nodeType="afterEffect">
                                            <p:stCondLst><p:cond delay="0"/></p:stCondLst>
                                            <p:childTnLst>
                                              <p:cmd type="call" cmd="playFrom(0.0)">
                                                <p:cBhvr>
                                                  <p:cTn id="6" dur="1" fill="hold"/>
                                                  <p:tgtEl><p:spTgt spid="{{shapeId}}"/></p:tgtEl>
                                                </p:cBhvr>
                                              </p:cmd>
                                            </p:childTnLst>
                                          </p:cTn>
                                        </p:par>
                                      </p:childTnLst>
                                    </p:cTn>
                                  </p:par>
                                </p:childTnLst>
                              </p:cTn>
                            </p:par>
                          </p:childTnLst>
                        </p:cTn>
                        <p:prevCondLst><p:cond evt="onPrev" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst>
                        <p:nextCondLst><p:cond evt="onNext" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst>
                      </p:seq>
                      <p:audio>
                        <p:cMediaNode vol="80000" showWhenStopped="0">
                          <p:cTn id="7" fill="hold" display="0">
                            <p:stCondLst><p:cond delay="indefinite"/><p:cond evt="onBegin" delay="0"><p:tn val="2"/></p:cond></p:stCondLst>
                            <p:endCondLst><p:cond evt="onStopAudio" delay="0"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:endCondLst>
                          </p:cTn>
                          <p:tgtEl><p:spTgt spid="{{shapeId}}"/></p:tgtEl>
                        </p:cMediaNode>
                      </p:audio>
                    </p:childTnLst>
                  </p:cTn>
                </p:par>
              </p:tnLst>
            </p:timing>
            """);

        // Order within a slide: cSld, clrMapOvr, transition, timing, extLst
        if (slide.GetFirstChild<SlideExtensionList>() is { } extensions)
        {
            slide.InsertBefore(timing, extensions);
        }
        else
        {
            slide.Append(timing);
        }
    }

    private async Task TryAttachMediaAsync(PresentationDocument document, SlidePart slidePart, string mediaFileName,
        MediaType mediaType, string imageShape, string audioShape, string videoShape, CancellationToken ct)
    {
        try
        {
            var mediaBytes = await mediaService.LoadAsync(
                fileName: mediaFileName,
                ct: ct);

            if (mediaType == MediaType.Audio)
            {
                var isReplaced = ReplaceMedia(
                    document: document,
                    slidePart: slidePart,
                    bytes: mediaBytes,
                    fileName: mediaFileName,
                    shapeName: audioShape,
                    isVideo: false);

                if (!isReplaced)
                {
                    exportNotifier.Warn(
                        $"No audio shape \"{audioShape}\" with a sound found in the template slide, the audio starts with the slide instead: {mediaFileName}");

                    AddBackgroundAudio(
                        document: document,
                        slidePart: slidePart,
                        audioBytes: mediaBytes,
                        fileName: mediaFileName);
                }
            }
            else if (mediaType == MediaType.Video)
            {
                var isReplaced = ReplaceMedia(
                    document: document,
                    slidePart: slidePart,
                    bytes: mediaBytes,
                    fileName: mediaFileName,
                    shapeName: videoShape,
                    isVideo: true);

                if (!isReplaced)
                {
                    exportNotifier.Warn(
                        $"No video shape \"{videoShape}\" with a video found in the template slide, the video was skipped: {mediaFileName}");
                }
            }
            else
            {
                ReplaceMediaImage(
                    slidePart: slidePart,
                    imageBytes: mediaBytes,
                    fileName: mediaFileName,
                    imageShape: imageShape);
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            exportNotifier.Warn($"Media file not found: {mediaFileName}");
        }
    }

    #endregion Private Methods
}
